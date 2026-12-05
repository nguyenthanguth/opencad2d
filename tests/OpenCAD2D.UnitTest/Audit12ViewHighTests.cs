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

        // Row 5: WindowPolygon, CrossingPolygon, Fence, FenceAlong respect DisplayItem2.BlockClip.
        [Fact]
        public void PickIndex_PolygonAndFence_RespectBlockClip()
        {
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.25, null);
            var clip = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, -5.0, 10.0, -5.0, 10.0, 5.0, 0.0, 5.0 }, new double[4]),
                null
            );
            var line = new DisplayPolyline2(new[] { 0.0, 0.0, 100.0, 0.0 }, false, style, "B1", "0")
            {
                BlockClip = clip,
            };
            list.Add(line);
            var index = new PickIndex(list);

            // WindowPolygon enclosing visible clipped portion [0,10]x{0} selects B1 even though (100,0) is outside.
            GeoPoint2[] winVisible =
            {
                new GeoPoint2(-1, -1),
                new GeoPoint2(11, -1),
                new GeoPoint2(11, 11),
                new GeoPoint2(-1, 11),
            };
            Assert.Equal(new[] { "B1" }, index.WindowPolygon(winVisible));

            // CrossingPolygon whose bbox touches visible bounds [0,10]x{0} but whose interior only meets hidden (45..50, 0).
            GeoPoint2[] cpHidden =
            {
                new GeoPoint2(1, -4),
                new GeoPoint2(55, -4),
                new GeoPoint2(55, 1),
                new GeoPoint2(45, 1),
                new GeoPoint2(45, -2),
                new GeoPoint2(1, -2),
            };
            Assert.Empty(index.CrossingPolygon(cpHidden));

            // Fence whose bbox touches visible bounds [0,10]x{0} but only crosses the hidden part at x=50.
            GeoPoint2[] fenceHidden = { new GeoPoint2(2, -2), new GeoPoint2(50, -2), new GeoPoint2(50, 2) };
            Assert.Empty(index.Fence(fenceHidden));
            Assert.Empty(index.FenceAlong(fenceHidden));

            // Fence crossing visible part at x=5 hits B1.
            GeoPoint2[] fenceVisible = { new GeoPoint2(5, -2), new GeoPoint2(5, 2) };
            Assert.Equal(new[] { "B1" }, index.Fence(fenceVisible));
            Assert.Equal(new[] { "B1" }, index.FenceAlong(fenceVisible));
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
    }
}
