using System;
using System.Collections.Generic;
using System.Reflection;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit26 findings #3, #4, #5, #18, #19, #20, #21, #51, #52, #53, #54 in PickIndex.</summary>
    public sealed class Audit26CorePickIndexTests
    {
        private static readonly DisplayStyle Style = new DisplayStyle(0xFFFFFF, 0.25, null);

        // Audit26 #3: WindowPolygon must not select an entity whose clipped geometry is completely invisible.
        [Fact]
        public void WindowPolygon_CompletelyClippedAwayLineAndRay_AreNotSelected()
        {
            var triClip = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, 0.0, 10.0, 0.0, 0.0, 10.0 }, new[] { 0.0, 0.0, 0.0 }),
                null
            );

            var list = new DisplayList2();
            list.Add(
                new DisplayPolyline2(new[] { 0.0, 15.0, 15.0, 0.0 }, false, Style, "L1", "0") { BlockClip = triClip }
            );
            list.Add(new DisplayRay2(0.0, 15.0, 1.0, -1.0, true, Style, "R1", "0") { BlockClip = triClip });
            var index = new PickIndex(list);

            GeoPoint2[] ring = { new GeoPoint2(1, 1), new GeoPoint2(2, 1), new GeoPoint2(2, 2), new GeoPoint2(1, 2) };

            Assert.Empty(index.CrossingPolygon(ring));
            Assert.Empty(index.WindowPolygon(ring));
        }

        // Audit26 #4: Curved hole in BlockClip must not drop hole edges due to _fine vs RegionRing flattening mismatch.
        [Fact]
        public void PickAndFence_ClippedFillWithCircularHole_HitsHoleBoundary()
        {
            var outer = new DisplayClip2(
                new[] { -200.0, -200.0, 200.0, -200.0, 200.0, 200.0, -200.0, 200.0 },
                new[] { 0.0, 0.0, 0.0, 0.0 },
                new[] { new DisplayClip2(new[] { -100.0, 0.0, 100.0, 0.0 }, new[] { 1.0, 1.0 }) }
            );
            var clip = new DisplayClipRegion(outer, null);

            var list = new DisplayList2();
            list.Add(
                new DisplayFill2(
                    new[] { new[] { -500.0, -500.0, 500.0, -500.0, 500.0, 500.0, -500.0, 500.0 } },
                    false,
                    Style,
                    "H1",
                    "0"
                )
                {
                    BlockClip = clip,
                }
            );
            var index = new PickIndex(list);

            // (0, 99.5) is 0.5 units from the circular hole boundary (radius 100), inside tolerance 1.0.
            Assert.Equal(new[] { "H1" }, index.Pick(0.0, 99.5, 1.0));
            // Fence from center of hole (0, 0) out to (0, 105) crosses the circular hole boundary at (0, 100).
            Assert.Equal(new[] { "H1" }, index.Fence(new[] { new GeoPoint2(0, 0), new GeoPoint2(0, 105) }));
        }

        // Audit26 #5: DisplayText2 with polygonal BlockClip, unclipped CrossingPolygon inside text, and rotated text Crossing.
        [Fact]
        public void PickIndex_TextWithPolygonClipAndUnclippedCrossingPolygon_MatchesGeometry()
        {
            // (1) Text [0,0,100,100] clipped by diamond [(30,20),(40,30),(30,40),(20,30)] wholly inside text.
            var diamondClip = new DisplayClipRegion(
                new DisplayClip2(
                    new[] { 30.0, 20.0, 40.0, 30.0, 30.0, 40.0, 20.0, 30.0 },
                    new[] { 0.0, 0.0, 0.0, 0.0 }
                ),
                null
            );
            var textClipped = new DisplayText2("X", 0.0, 0.0, 100.0, 0.0, 1.0, 0, 0, Style, "T1", "0", null, 0.0);
            textClipped.SetMeasure(100.0, 0.0);
            textClipped.BlockClip = diamondClip;

            var list1 = new DisplayList2();
            list1.Add(textClipped);
            var index1 = new PickIndex(list1);

            GeoPoint2[] aroundDiamond =
            {
                new GeoPoint2(10, 10),
                new GeoPoint2(50, 10),
                new GeoPoint2(50, 50),
                new GeoPoint2(10, 50),
            };
            GeoPoint2[] insideDiamond =
            {
                new GeoPoint2(29, 29),
                new GeoPoint2(31, 29),
                new GeoPoint2(31, 31),
                new GeoPoint2(29, 31),
            };

            Assert.Equal(new[] { "T1" }, index1.CrossingPolygon(aroundDiamond));
            Assert.Equal(new[] { "T1" }, index1.Fence(new[] { new GeoPoint2(10, 30), new GeoPoint2(50, 30) }));
            Assert.Empty(index1.WindowPolygon(insideDiamond));

            // (2) Unclipped text [0,0,100,100]: CrossingPolygon wholly inside text box must select it (matching Crossing).
            var textUnclipped = new DisplayText2("X", 0.0, 0.0, 100.0, 0.0, 1.0, 0, 0, Style, "T2", "0", null, 0.0);
            textUnclipped.SetMeasure(100.0, 0.0);
            var list2 = new DisplayList2();
            list2.Add(textUnclipped);
            var index2 = new PickIndex(list2);

            GeoPoint2[] insideText =
            {
                new GeoPoint2(20, 20),
                new GeoPoint2(40, 20),
                new GeoPoint2(40, 40),
                new GeoPoint2(20, 40),
            };
            Assert.Equal(new[] { "T2" }, index2.Crossing(new DisplayBox(20, 20, 40, 40)));
            Assert.Equal(new[] { "T2" }, index2.CrossingPolygon(insideText));

            // (3) Rotated text at -45 deg from (0,15) to (15,0) (narrow strip above diagonal y = 15 - x), clipped by [0,0,10,10]:
            // visible part lies only in upper-right corner (x+y >= 15, x<=10, y<=10 => y >= 5). Crossing [0,0,15,3] misses it.
            var clip10 = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, 0.0, 10.0, 0.0, 10.0, 10.0, 0.0, 10.0 }, new[] { 0.0, 0.0, 0.0, 0.0 }),
                null
            );
            var textRot = new DisplayText2("X", 0.0, 15.0, 1.0, -Math.PI / 4.0, 1.0, 0, 0, Style, "T3", "0", null, 0.0);
            textRot.SetMeasure(Math.Sqrt(2.0) * 15.0, 0.0);
            textRot.BlockClip = clip10;

            var list3 = new DisplayList2();
            list3.Add(textRot);
            var index3 = new PickIndex(list3);
            Assert.Empty(index3.Crossing(new DisplayBox(0, 0, 15, 3)));
        }

        // Audit26 #18: Window(DisplayBox) must test actual clipped geometry, not AABB VisibleBounds.
        [Fact]
        public void Window_ClippedGeometry_NoFalseNegativeAndNoFalsePositive()
        {
            var rectClip = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, 0.0, 100.0, 0.0, 100.0, 10.0, 0.0, 10.0 }, new[] { 0.0, 0.0, 0.0, 0.0 }),
                null
            );
            var triClip = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, 0.0, 10.0, 0.0, 0.0, 10.0 }, new[] { 0.0, 0.0, 0.0 }),
                null
            );

            var list = new DisplayList2();
            // Visible piece is (0,0)->(10,10), wholly inside [-1,-1,11,11], though VisibleBounds is [0,0,100,10].
            list.Add(
                new DisplayPolyline2(new[] { 0.0, 0.0, 100.0, 100.0 }, false, Style, "L1", "0") { BlockClip = rectClip }
            );
            // Visible piece is empty, though VisibleBounds is [0,0,10,10].
            list.Add(
                new DisplayPolyline2(new[] { 0.0, 15.0, 15.0, 0.0 }, false, Style, "L2", "0") { BlockClip = triClip }
            );
            var index = new PickIndex(list);

            var box = new DisplayBox(-1, -1, 11, 11);
            Assert.Equal(new[] { "L1" }, index.Window(box));
            Assert.Equal(new[] { "L1" }, index.Crossing(box));
        }

        // Audit26 #19: MeetsSegment must scale cross-product tolerance by segment length squared, not Max(1, len).
        [Fact]
        public void WindowPolygonAndFence_MicroScaleCoordinates_DoNotInflateCollinearityTolerance()
        {
            var list = new DisplayList2();
            list.Add(new DisplayPolyline2(new[] { 4E-7, 4E-7, 6E-7, 6E-7 }, false, Style, "S1", "0"));
            var index = new PickIndex(list);

            GeoPoint2[] diamond =
            {
                new GeoPoint2(0.0, 5E-7),
                new GeoPoint2(5E-7, 0.0),
                new GeoPoint2(1E-6, 5E-7),
                new GeoPoint2(5E-7, 1E-6),
            };

            Assert.Equal(new[] { "S1" }, index.WindowPolygon(diamond));
            Assert.Empty(index.Fence(new[] { new GeoPoint2(0.0, 5E-7), new GeoPoint2(5E-7, 0.0) }));
        }

        // Audit26 #20: Picking a large clipped circle at tight tolerance must not miss between chord vertices.
        [Fact]
        public void Pick_LargeClippedCircleAtChordMidpoint_StillPicksAtTightTolerance()
        {
            var clip = new DisplayClipRegion(
                new DisplayClip2(
                    new[] { -20000.0, -20000.0, 20000.0, -20000.0, 20000.0, 20000.0, -20000.0, 20000.0 },
                    new[] { 0.0, 0.0, 0.0, 0.0 }
                ),
                null
            );

            var list = new DisplayList2();
            list.Add(new DisplayArc2(0.0, 0.0, 10000.0, 0.0, 2.0 * Math.PI, Style, "C1", "0") { BlockClip = clip });
            var index = new PickIndex(list);

            double angle = Math.PI / 71.0;
            double px = 10000.0 * Math.Cos(angle);
            double py = 10000.0 * Math.Sin(angle);

            Assert.Equal(new[] { "C1" }, index.Pick(px, py, 1.0));
        }

        // Audit26 #21: HiddenClipFrame carrying an outer BlockClip must use ClippedDistanceTo and ClippedTouches.
        [Fact]
        public void PickAndCrossing_NestedHiddenClipFrame_RespectsOuterBlockClip()
        {
            var clip10 = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, 0.0, 10.0, 0.0, 10.0, 10.0, 0.0, 10.0 }, new[] { 0.0, 0.0, 0.0, 0.0 }),
                null
            );
            var list1 = new DisplayList2();
            list1.AddHiddenClipFrame(
                new DisplayPolyline2(new[] { 0.0, 15.0, 15.0, 0.0, 15.0, 15.0 }, true, Style, "A1", "0")
                {
                    BlockClip = clip10,
                }
            );
            list1.AddRun("A1", 0, 0, null);
            var index1 = new PickIndex(list1);

            Assert.Empty(index1.Crossing(new DisplayBox(0, 0, 15, 3)));

            var clip8 = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, 0.0, 8.0, 0.0, 8.0, 8.0, 0.0, 8.0 }, new[] { 0.0, 0.0, 0.0, 0.0 }),
                null
            );
            var list2 = new DisplayList2();
            list2.AddHiddenClipFrame(
                new DisplayPolyline2(new[] { 0.0, 0.0, 10.0, 0.0, 10.0, 10.0, 0.0, 10.0 }, true, Style, "A2", "0")
                {
                    BlockClip = clip8,
                }
            );
            list2.AddRun("A2", 0, 0, null);
            var index2 = new PickIndex(list2);

            // At (9, 5), the edge x=10 is outside clip [0,8]^2; nearest visible part is (8, 0) or (8, 8) (~3.16 away > 1.1).
            Assert.Empty(index2.Pick(9.0, 5.0, 1.1));
        }

        // Audit26 #51: Top/First must not compare item indices with run indices when !runs.IsWhole.
        [Fact]
        public void Pick_ByDrawOrderWhenRunsNotWhole_OrdersHiddenClipFrameAfterEarlierMultiItemEntity()
        {
            var list = new DisplayList2();
            // Entity "A" has 5 items in run 0 (indices 0..4), plus an orphan item with no run so runs.IsWhole == false.
            for (int k = 0; k < 5; k++)
            {
                list.Add(new DisplayPolyline2(new[] { 0.0, 0.0, 10.0, 0.0 }, false, Style, "A", "0"));
            }

            list.AddRun("A", 0, 0, null);
            // Make runs.IsWhole == false by adding an item outside any run (matching partial/synthetic display lists).
            list.Add(new DisplayPolyline2(new[] { 100.0, 100.0, 110.0, 100.0 }, false, Style, "Z", "0"));

            // Entity "B" is drawn AFTER "A" and has only a HiddenClipFrame at run 1 (Start = 6).
            list.AddHiddenClipFrame(
                new DisplayPolyline2(new[] { 0.0, 0.0, 10.0, 0.0, 10.0, 10.0, 0.0, 10.0 }, true, Style, "B", "0")
            );
            list.AddRun("B", list.Items.Count, 0, null);

            var index = new PickIndex(list) { ByDrawOrder = true };
            IReadOnlyList<string> picked = index.Pick(5.0, 0.0, 0.5);
            Assert.Equal(new[] { "B", "A" }, picked);
        }

        // Audit26 #52: PointInClip must scale tolerance with clip size, and CollectRingCuts must not overflow at 1e80.
        [Fact]
        public void PickIndex_TinyClipAndHugeSegment_DoNotFalseMatchOrOverflow()
        {
            // Tiny clip [0, 1e-10]^2: diagonal (0,0)->(1e-9,1e-9) must only keep [0, 1e-10] and not the outside tail [1e-10, 1e-9].
            var tinyClip = new DisplayClipRegion(
                new DisplayClip2(
                    new[] { 0.0, 0.0, 1E-10, 0.0, 1E-10, 1E-10, 0.0, 1E-10 },
                    new[] { 0.0, 0.0, 0.0, 0.0 }
                ),
                null
            );
            var pieces = new List<double>();
            PickIndex.ClipSegmentToRegion(tinyClip, 0.0, 0.0, 1E-9, 1E-9, pieces);
            Assert.Equal(4, pieces.Count);
            Assert.True(Math.Abs(pieces[2] - 1E-10) <= 1E-15);
            Assert.True(Math.Abs(pieces[3] - 1E-10) <= 1E-15);

            // Huge segment (length ~1e80) crossing a huge clip [-1e80, 1e80] x [-1e80, 1e80] must still clip properly.
            var hugeClip = new DisplayClipRegion(
                new DisplayClip2(
                    new[] { -1E80, -1E80, 1E80, -1E80, 1E80, 1E80, -1E80, 1E80 },
                    new[] { 0.0, 0.0, 0.0, 0.0 }
                ),
                null
            );
            pieces.Clear();
            PickIndex.ClipSegmentToRegion(hugeClip, -2E80, 0.0, 2E80, 0.0, pieces);
            Assert.Equal(4, pieces.Count);
            Assert.True(Math.Abs(pieces[0] - (-1E80)) <= 1E68);
            Assert.True(Math.Abs(pieces[2] - 1E80) <= 1E68);
        }

        // Audit26 #53: Chains must use DisplayViewport2.Clip (VPCLIP) rather than rectangular Bounds.
        [Fact]
        public void FenceAndCrossingPolygon_CircularClippedViewport_UsesClipOutlineNotBounds()
        {
            var vp = new DisplayViewport2(
                50.0,
                50.0,
                100.0,
                100.0,
                0.0,
                0.0,
                1.0,
                0.0,
                new DisplayList2(),
                null,
                Style,
                "VP1",
                "0"
            )
            {
                Clip = new DisplayClip2(new[] { 0.0, 50.0, 100.0, 50.0 }, new[] { 1.0, 1.0 }),
            };

            var list = new DisplayList2();
            list.Add(vp);
            var index = new PickIndex(list);

            // Corner (0,0)-(10,10) lies inside Bounds [0,100]^2 but ~16.6 units outside the circle centered at (50,50) r=50.
            Assert.Empty(index.Fence(new[] { new GeoPoint2(0, 0), new GeoPoint2(10, 10) }));
            Assert.Empty(
                index.CrossingPolygon(
                    new[] { new GeoPoint2(0, 0), new GeoPoint2(10, 0), new GeoPoint2(10, 10), new GeoPoint2(0, 10) }
                )
            );
        }

        // Audit26 #54: Pure append/truncate in TryUpdateByDiff hits the in-place fast path without allocating _slotToIndex.
        [Fact]
        public void TryUpdate_PureAppendAndTruncate_UsesInPlaceFastPathWithoutSlotMap()
        {
            var oldList = new DisplayList2();
            var items = new List<DisplayItem2>();
            for (int i = 0; i < 10; i++)
            {
                var line = new DisplayPolyline2(new[] { i * 10.0, 0.0, i * 10.0, 10.0 }, false, Style, "L" + i, "0");
                items.Add(line);
                oldList.Add(line);
            }

            var index = new PickIndex(oldList);

            // Append 1 item.
            var appended = new DisplayList2();
            foreach (DisplayItem2 item in items)
            {
                appended.Add(item);
            }

            var extra = new DisplayPolyline2(new[] { 100.0, 0.0, 100.0, 10.0 }, false, Style, "L10", "0");
            appended.Add(extra);

            Assert.True(
                index.TryUpdate(appended, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "L10" }, false, true)
            );

            FieldInfo slotMapField = typeof(PickIndex).GetField(
                "_slotToIndex",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            Assert.NotNull(slotMapField);
            Assert.Null(slotMapField.GetValue(index));
            Assert.Equal(new[] { "L10" }, index.Pick(100.0, 5.0, 0.5));

            // Truncate back to 10 items.
            Assert.True(
                index.TryUpdate(oldList, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "L10" }, false, true)
            );
            Assert.Null(slotMapField.GetValue(index));
            Assert.Empty(index.Pick(100.0, 5.0, 0.5));
        }
    }
}
