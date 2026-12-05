using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit12 HIGH findings in the view, clip, pick, handle and viewport files.</summary>
    public sealed class Audit12ViewHighTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);

        // Row 3: PickIndex.CellRange overflows (int)Math.Floor before clamping.
        [Fact]
        public void PickIndex_CrossingWithHugeMaxCoordinate_DoesNotOverflowCellRange()
        {
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.25, null);
            for (int i = 0; i <= 100; i++)
            {
                list.Add(new DisplayPolyline2(new[] { (double)i, 0.0, (double)i, 100.0 }, false, style, "L" + i, "0"));
            }

            var index = new PickIndex(list);
            IReadOnlyList<string> hit = index.Crossing(new DisplayBox(50, 0, 3E10, 100));

            Assert.Contains("L75", hit);
            Assert.Contains("L100", hit);
        }

        // Row 4: CrossingPolygon and WindowPolygon at vertices, edges, and fills.
        [Fact]
        public void PickIndex_CrossingPolygon_TakesSegmentsThroughVerticesTouchingEdgesAndFills()
        {
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.25, null);
            list.Add(new DisplayPolyline2(new[] { -5.0, -5.0, 15.0, 15.0 }, false, style, "DIAG", "0"));
            list.Add(new DisplayPolyline2(new[] { 5.0, 10.0, 5.0, 15.0 }, false, style, "TOUCH", "0"));
            list.Add(new DisplayPolyline2(new[] { 0.0, 10.0, 10.0, 10.0 }, false, style, "EDGE", "0"));
            list.Add(new DisplayPolyline2(new[] { 2.0, 2.0, 8.0, 8.0 }, false, style, "IN", "0"));
            var index = new PickIndex(list);

            GeoPoint2[] square =
            {
                new GeoPoint2(0, 0),
                new GeoPoint2(10, 0),
                new GeoPoint2(10, 10),
                new GeoPoint2(0, 10),
            };

            IReadOnlyList<string> cp = index.CrossingPolygon(square);
            Assert.Equal(new[] { "DIAG", "EDGE", "IN", "TOUCH" }, cp);

            IReadOnlyList<string> wp = index.WindowPolygon(square);
            Assert.Equal(new[] { "IN" }, wp);

            // DisplayFill2 [0,10]^2 with CP ring whose first vertex lies on the top edge y=10.
            var fillList = new DisplayList2();
            fillList.Add(
                new DisplayFill2(
                    new[] { new[] { 0.0, 0.0, 10.0, 0.0, 10.0, 10.0, 0.0, 10.0 } },
                    false,
                    style,
                    "FILL",
                    "0"
                )
            );
            var fillIndex = new PickIndex(fillList);
            GeoPoint2[] tri = { new GeoPoint2(5, 10), new GeoPoint2(3, 5), new GeoPoint2(7, 5) };
            Assert.Equal(new[] { "FILL" }, fillIndex.CrossingPolygon(tri));
        }

        // Row 5: WindowPolygon, CrossingPolygon, Fence, FenceAlong respect XCLIP (matching AutoCAD 2021 probe3).
        [Fact]
        public void PickIndex_PolygonAndFence_RespectBlockClip()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "XCLIPFRAME", "0");
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            string lineHandle = All<DxfLine>(document.ModelSpace).Single().Handle;
            Run(session, "-BLOCK", "B1", P(0, 0), new[] { lineHandle }, Enter);
            Run(session, "-INSERT", "B1", P(0, 0), "1", "1", "0");
            string insertHandle = All<DxfBlockReference>(document.ModelSpace).Single().Handle;
            Run(session, "XCLIP", new[] { insertHandle }, Enter, "N", "R", P(0, -5), P(10, 5));

            PickIndex index = document.GetPickIndex(document.ModelSpace);

            // AutoCAD 2021 R5-XF0-WP-11: clip boundary [0,10]x[-5,5] extends below y=-1, so WP (-1,-1)-(11,11) is MISS.
            GeoPoint2[] wp11 =
            {
                new GeoPoint2(-1, -1),
                new GeoPoint2(11, -1),
                new GeoPoint2(11, 11),
                new GeoPoint2(-1, 11),
            };
            Assert.Empty(index.WindowPolygon(wp11));

            // AutoCAD 2021 R5-XF0-WP-6: encloses both the visible line [0,10]x{0} and clip boundary [0,10]x[-5,5] -> HIT.
            GeoPoint2[] wp6 =
            {
                new GeoPoint2(-1, -6),
                new GeoPoint2(11, -6),
                new GeoPoint2(11, 6),
                new GeoPoint2(-1, 6),
            };
            Assert.Equal(new[] { insertHandle }, index.WindowPolygon(wp6));

            // AutoCAD 2021 R5-XF0-CP-hid: only meets hidden portion (45..55, 0) -> MISS.
            GeoPoint2[] cpHidden =
            {
                new GeoPoint2(45, -2),
                new GeoPoint2(55, -2),
                new GeoPoint2(55, 2),
                new GeoPoint2(45, 2),
            };
            Assert.Empty(index.CrossingPolygon(cpHidden));

            // AutoCAD 2021 R5-XF0-CP-vis: crosses visible portion -> HIT.
            GeoPoint2[] cpVisible =
            {
                new GeoPoint2(5, -2),
                new GeoPoint2(55, -2),
                new GeoPoint2(55, 2),
                new GeoPoint2(5, 2),
            };
            Assert.Equal(new[] { insertHandle }, index.CrossingPolygon(cpVisible));

            // AutoCAD 2021 R5-XF0-F-hid: crosses hidden portion at x=50 -> MISS.
            GeoPoint2[] fenceHidden = { new GeoPoint2(50, -2), new GeoPoint2(50, 2) };
            Assert.Empty(index.Fence(fenceHidden));
            Assert.Empty(index.FenceAlong(fenceHidden));

            // AutoCAD 2021 R5-XF0-F-vis: crosses visible portion at x=5 -> HIT.
            GeoPoint2[] fenceVisible = { new GeoPoint2(5, -2), new GeoPoint2(5, 2) };
            Assert.Equal(new[] { insertHandle }, index.Fence(fenceVisible));
            Assert.Equal(new[] { insertHandle }, index.FenceAlong(fenceVisible));
        }

        // B2 (Round 2): Clipped fills (hatches, solids, wipeouts in an XCLIPped block) hit on Crossing, CP and Pick near clip edge.
        [Fact]
        public void PickIndex_ClippedFill_CrossingCrossingPolygonAndPickHitVisiblePart()
        {
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.25, null);
            var clip = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, 0.0, 10.0, 0.0, 10.0, 10.0, 0.0, 10.0 }, new double[4]),
                null
            );
            var fill = new DisplayFill2(
                new[] { new[] { -50.0, -50.0, 100.0, -50.0, 100.0, 100.0, -50.0, 100.0 } },
                false,
                style,
                "H1",
                "0"
            )
            {
                BlockClip = clip,
            };
            list.Add(fill);
            var index = new PickIndex(list);

            // Crossing strip across the visible fill through clip edges (no corner or clip vertex inside).
            Assert.Equal(new[] { "H1" }, index.Crossing(new DisplayBox(-5, 4, 15, 6)));

            // CrossingPolygon over the same strip.
            GeoPoint2[] strip =
            {
                new GeoPoint2(-5, 4),
                new GeoPoint2(15, 4),
                new GeoPoint2(15, 6),
                new GeoPoint2(-5, 6),
            };
            Assert.Equal(new[] { "H1" }, index.CrossingPolygon(strip));

            // Pick near the clip edge where the pickbox overlaps the visible fill.
            Assert.Equal(new[] { "H1" }, index.Pick(10.5, 5.0, 1.0));

            // Hidden part of the fill must still MISS.
            Assert.Empty(index.Crossing(new DisplayBox(20, 20, 25, 25)));
            Assert.Empty(index.Pick(20.0, 5.0, 1.0));

            // Also verify end-to-end through an XCLIPped block containing a solid hatch (matching rv1.console.txt).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "XCLIPFRAME", "0");
            Run(session, "REC", P(-50, -50), P(100, 100));
            string rectHandle = All<DxfPolyline>(document.ModelSpace).Single().Handle;
            Run(session, "-HATCH", "P", "SOLID", "S", new[] { rectHandle }, Enter, Enter);
            string hatchHandle = All<DxfHatch>(document.ModelSpace).Single().Handle;
            Run(session, "-BLOCK", "HB", P(0, 0), new[] { rectHandle, hatchHandle }, Enter);
            Run(session, "-INSERT", "HB", P(0, 0), "1", "1", "0");
            string insHandle = All<DxfBlockReference>(document.ModelSpace).Single().Handle;
            Run(session, "XCLIP", new[] { insHandle }, Enter, "N", "R", P(0, 0), P(10, 10));

            PickIndex docIndex = document.GetPickIndex(document.ModelSpace);
            Assert.Equal(new[] { insHandle }, docIndex.Crossing(new DisplayBox(-5, 4, 15, 6)));
            Assert.Equal(new[] { insHandle }, docIndex.CrossingPolygon(strip));
            Assert.Equal(new[] { insHandle }, docIndex.Pick(10.5, 5.0, 1.0));
            Assert.Empty(docIndex.Crossing(new DisplayBox(20, 20, 25, 25)));
        }

        // Row 6: R12 DXF with HEADER+$HANDSEED (no $HANDLING), or empty R12 with $HANDLING 0, must turn on $HANDLING 1.
        [Fact]
        public void CadDocument_R12WithHandseedOrNoEntities_EnablesWritesHandles()
        {
            string r12WithSeedNoHandling = string.Join(
                "\n",
                "  0",
                "SECTION",
                "  2",
                "HEADER",
                "  9",
                "$ACADVER",
                "  1",
                "AC1009",
                "  9",
                "$HANDSEED",
                "  5",
                "100",
                "  0",
                "ENDSEC",
                "  0",
                "SECTION",
                "  2",
                "ENTITIES",
                "  0",
                "LINE",
                "  8",
                "0",
                " 10",
                "0.0",
                " 20",
                "0.0",
                " 11",
                "10.0",
                " 21",
                "0.0",
                "  0",
                "ENDSEC",
                "  0",
                "EOF",
                ""
            );
            using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(r12WithSeedNoHandling)))
            {
                DxfDatabase db = DxfDatabase.Open(ms);
                CadDocument doc = CadDocument.From(db, "r12seed.dxf");
                Run(Session(doc), "LINE", P(0, 0), P(5, 0), Enter);
                Assert.All(All<DxfLine>(doc.ModelSpace), line => Assert.False(string.IsNullOrEmpty(line.Handle)));
            }

            string r12EmptyHandlingZero = string.Join(
                "\n",
                "  0",
                "SECTION",
                "  2",
                "HEADER",
                "  9",
                "$ACADVER",
                "  1",
                "AC1009",
                "  9",
                "$HANDLING",
                " 70",
                "     0",
                "  0",
                "ENDSEC",
                "  0",
                "SECTION",
                "  2",
                "ENTITIES",
                "  0",
                "ENDSEC",
                "  0",
                "EOF",
                ""
            );
            using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(r12EmptyHandlingZero)))
            {
                DxfDatabase db = DxfDatabase.Open(ms);
                CadDocument doc = CadDocument.From(db, "r12empty.dxf");
                Run(Session(doc), "LINE", P(0, 0), P(5, 0), Enter);
                DxfLine added = Assert.Single(All<DxfLine>(doc.ModelSpace));
                Assert.False(string.IsNullOrEmpty(added.Handle));
            }
        }

        // Row 7: VPMAX -> VPMIN -> UNDO must restore Maximized state (and REDO must clear it again).
        [Fact]
        public void MaximizedViewport_UndoOfVpmin_RestoresMaximizedStateAndRedoClearsIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "MV", P(270, 30), P(330, 90));
            string first = All<DxfViewport>(document.CurrentSpace)[
                All<DxfViewport>(document.CurrentSpace).Count - 2
            ].Handle;
            var view = new CadView(1000, 600);
            view.ZoomTo(new DisplayBox(0, 0, 400, 240), 0.0);
            session.View = view;

            Run(session, "VPMAX", new[] { first });
            Assert.True(document.IsViewportMaximized);
            Assert.Equal(first, document.MaximizedViewportHandle);

            Run(session, "VPMIN");
            Assert.False(document.IsViewportMaximized);

            Assert.True(document.Undo());
            Assert.True(document.IsViewportMaximized);
            Assert.Equal(first, document.MaximizedViewportHandle);

            // VPMIN must work again after undoing the earlier VPMIN.
            Run(session, "VPMIN");
            Assert.False(document.IsViewportMaximized);

            Assert.True(document.Undo());
            Assert.True(document.IsViewportMaximized);
            Assert.True(document.Redo());
            Assert.False(document.IsViewportMaximized);
        }

        // Row 7 (Round 2): Cached/indexed maximized resolution stays accurate across many edits, groups and trimmed history.
        [Fact]
        public void MaximizedViewport_TrimmedHistoryAndManyEdits_ResolvesAccuratelyWithoutHistoryWalk()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string vp = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            var view = new CadView(1000, 600);
            view.ZoomTo(new DisplayBox(0, 0, 400, 240), 0.0);
            session.View = view;

            Run(session, "VPMAX", new[] { vp });
            Assert.Equal(vp, document.MaximizedViewportHandle);

            // Many unrelated edits and repeated queries.
            for (int i = 0; i < 20; i++)
            {
                Run(session, "LINE", P(i, 0), P(i, 10), Enter);
                Assert.Equal(vp, document.MaximizedViewportHandle);
            }

            // Drop prior history with UNDO Control One, then run VPMIN as the sole undoable step.
            Run(session, "UNDO", "C", "O");
            Assert.Equal(vp, document.MaximizedViewportHandle);

            Run(session, "VPMIN");
            Assert.False(document.IsViewportMaximized);

            // Undoing VPMIN restores maximized state, and Redo clears it again.
            Assert.True(document.Undo());
            Assert.True(document.IsViewportMaximized);
            Assert.Equal(vp, document.MaximizedViewportHandle);
            Assert.True(document.Redo());
            Assert.False(document.IsViewportMaximized);

            // Re-enable full undo and verify grouped VPMAX -> CancelGroup and EndGroup -> Undo/Redo.
            Run(session, "UNDO", "C", "A");
            document.BeginGroup("G1");
            Assert.True(document.MaximizeViewport(vp, new DisplayBox(0, 0, 400, 240)).Succeeded);
            Assert.True(document.IsViewportMaximized);
            document.CancelGroup();
            Assert.False(document.IsViewportMaximized);

            document.BeginGroup("G2");
            Assert.True(document.MaximizeViewport(vp, new DisplayBox(0, 0, 400, 240)).Succeeded);
            document.EndGroup();
            Run(session, "LINE", P(100, 0), P(100, 10), Enter);
            Assert.Equal(vp, document.MaximizedViewportHandle);
            Assert.True(document.Undo());
            Assert.Equal(vp, document.MaximizedViewportHandle);
            Assert.True(document.Undo());
            Assert.False(document.IsViewportMaximized);
            Assert.True(document.Redo());
            Assert.Equal(vp, document.MaximizedViewportHandle);
        }

        // Row 8: CadViewportClips.OutlineOf returns an outline for a REGION made from a closed ELLIPSE.
        [Fact]
        public void CadViewportClips_OutlineOf_HandlesSingleClosedEllipseRegion()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string vpHandle = All<DxfViewport>(document.CurrentSpace).Last().Handle;

            Run(session, "ELLIPSE", "C", P(110, 60), P(150, 60), P(110, 80));
            string ellipseHandle = All<DxfEllipse>(document.CurrentSpace).Single().Handle;
            Run(session, "REGION", new[] { ellipseHandle }, Enter);
            string regionHandle = All<DxfUnknownEntity>(document.CurrentSpace)
                .Single(e => e.DxfName == "REGION")
                .Handle;
            Run(session, "VPCLIP", new[] { vpHandle }, new[] { regionHandle });

            DxfViewport viewport = Entity<DxfViewport>(document, vpHandle);
            DisplayClip2 outline = CadViewportClips.OutlineOf(viewport);

            Assert.NotNull(outline);
            Assert.True(outline.Contains(110.0, 60.0));
            Assert.False(outline.Contains(160.0, 60.0));
        }

        // Row 9: CadXClips.Inverted on a CW polygon must not self-intersect at the slit.
        [Fact]
        public void CadXClips_Inverted_ClockwisePolygonDoesNotSelfIntersect()
        {
            // Clockwise square (10,10)->(10,20)->(20,20)->(20,10).
            GeoPoint2[] cw =
            {
                new GeoPoint2(10, 10),
                new GeoPoint2(10, 20),
                new GeoPoint2(20, 20),
                new GeoPoint2(20, 10),
            };
            IReadOnlyList<GeoPoint2> ring = CadXClips.Inverted(cw, new GeoPoint2(0, 0), new GeoPoint2(30, 30));

            Assert.True(CadXClips.TryUninvert(ring, out _));
            Assert.False(HasSelfIntersection(ring));

            // Also verify 2-point inverted rectangle with descending corners (a.X < b.X, a.Y > b.Y -> CW).
            IReadOnlyList<GeoPoint2> rectRing = CadXClips.Inverted(
                new[] { new GeoPoint2(10, 20), new GeoPoint2(20, 10) },
                new GeoPoint2(0, 0),
                new GeoPoint2(30, 30)
            );
            Assert.False(HasSelfIntersection(rectRing));
        }

        private static bool HasSelfIntersection(IReadOnlyList<GeoPoint2> ring)
        {
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                GeoPoint2 a = ring[i];
                GeoPoint2 b = ring[(i + 1) % n];
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1)
                    {
                        continue;
                    }

                    GeoPoint2 c = ring[j];
                    GeoPoint2 d = ring[(j + 1) % n];
                    if (SegmentsTouch(a, b, c, d))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool SegmentsTouch(GeoPoint2 a, GeoPoint2 b, GeoPoint2 c, GeoPoint2 d)
        {
            if (
                Math.Max(a.X, b.X) < Math.Min(c.X, d.X)
                || Math.Min(a.X, b.X) > Math.Max(c.X, d.X)
                || Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y)
                || Math.Min(a.Y, b.Y) > Math.Max(c.Y, d.Y)
            )
            {
                return false;
            }

            double d1 = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            double d2 = (b.X - a.X) * (d.Y - a.Y) - (b.Y - a.Y) * (d.X - a.X);
            double d3 = (d.X - c.X) * (a.Y - c.Y) - (d.Y - c.Y) * (a.X - c.X);
            double d4 = (d.X - c.X) * (b.Y - c.Y) - (d.Y - c.Y) * (b.X - c.X);
            return !(d1 > 0 && d2 > 0) && !(d1 < 0 && d2 < 0) && !(d3 > 0 && d4 > 0) && !(d3 < 0 && d4 < 0);
        }

        // Row 10: CadTiledViewports.Save must reject invalid symbol names (|, \n, *Active, etc.).
        [Theory]
        [InlineData("A|B")]
        [InlineData("A\nB")]
        [InlineData("*Active")]
        [InlineData("Bad<Name")]
        public void CadTiledViewports_Save_RejectsInvalidConfigurationNames(string invalidName)
        {
            CadDocument document = Blank();
            Assert.Throws<ArgumentException>(() => document.TiledViewports.Save(invalidName));
        }

        // Row 10 / N1 (Round 2): -VPORTS Save with an invalid name prints AutoCAD's message and prompts again.
        [Theory]
        [InlineData("A|B")]
        [InlineData("*Active")]
        [InlineData("Bad<Name")]
        public void VportsSaveCommand_InvalidName_PrintsMessageAndPromptsAgain(string invalidName)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            int before = session.History.Count;

            Run(session, "-VPORTS", "S", invalidName, "GoodPlan");

            List<string> output = session.History.Skip(before).ToList();
            Assert.Contains("Invalid viewport configuration name.", output);
            Assert.DoesNotContain(output, line => line.Contains("*Error*"));
            Assert.NotNull(document.TiledViewports.Saved("GoodPlan"));
        }
    }
}
