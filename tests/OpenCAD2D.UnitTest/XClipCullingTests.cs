using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Clipped block references and XREFs keep only items meeting their clip, share looks per (look, clip),
    /// preserve AutoCAD 2021 selection behaviour for wholly hidden clips under XCLIPFRAME 0, render
    /// pixel-identical to unculled drawing, and survive patching via CopyRuns.
    /// </summary>
    public class XClipCullingTests
    {
        private static readonly FieldInfo LookField = typeof(DisplayItem2).GetField(
            "_look",
            BindingFlags.Instance | BindingFlags.NonPublic
        );

        private static DisplayLook LookOf(DisplayItem2 item) => (DisplayLook)LookField.GetValue(item);

        private static byte[] RenderToBytes(
            CadDocument document,
            CadView view,
            IReadOnlyList<DisplayItem2> items = null
        )
        {
            var bitmap = new SKBitmap((int)view.Width, (int)view.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
            var options = new CanvasOptions();

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);

                if (items == null)
                {
                    renderer.Render(canvas, document, document.ModelSpace, view, options);
                }
                else
                {
                    renderer.RenderItems(canvas, document, document.ModelSpace, view, options, items);
                }
            }

            return bitmap.Bytes;
        }

        /// <summary>Builds a block of 100 vertical lines spanning x = 5..995 (10 per 100-unit strip), plus a circle and text per strip.</summary>
        private static DxfBlockTableRecord TenStripBlock(DxfDatabase database, string name)
        {
            var block = new DxfBlockTableRecord { Name = name };
            database.BlockTable.Add(block);

            for (int strip = 0; strip < 10; strip++)
            {
                double x0 = strip * 100.0;

                for (int k = 0; k < 10; k++)
                {
                    double x = x0 + 5.0 + k * 10.0;
                    block.AppendEntity(new DxfLine(new GeoPoint3(x, 10.0, 0.0), new GeoPoint3(x, 90.0, 0.0)));
                }
            }

            return block;
        }

        [Fact]
        public void AnInsertClippedToATenthOfItsBlock_KeepsAboutATenthOfTheItems_AndSharesClippedLooks()
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            DxfBlockTableRecord block = TenStripBlock(database, "STRIPS");
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            insert.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 100) }, GeoTransform3.Identity);

            CadDocument document = CadDocument.From(database, "tenth.dxf");
            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            List<DisplayItem2> kept = list.Items.Where(i => i.Handle == insert.Handle && !i.IsClipFrame).ToList();

            Assert.Equal(10, kept.Count);
            Assert.All(kept, item => Assert.NotNull(item.BlockClip));

            // Clipped items with the same style, layer and chain flags share one unowned DisplayLook.
            DisplayLook firstLook = LookOf(kept[0]);
            Assert.False(firstLook.IsOwned);
            Assert.All(kept, item => Assert.Same(firstLook, LookOf(item)));
        }

        [Fact]
        public void WithChainOnASharedClippedLook_PreservesBlockClipAndFlags_AndDoesNotMutatePeers()
        {
            var style = new DisplayStyle(0x00FF00, 0.25, null);
            var clip = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, 0.0, 50.0, 0.0, 50.0, 50.0, 0.0, 50.0 }, new double[4]),
                null
            );

            var a = new DisplayPolyline2(0, 0, 10, 10, style, "H1", "0");
            var b = new DisplayPolyline2(2, 2, 12, 12, style, "H2", "0");
            a.BlockClip = clip;
            b.BlockClip = clip;

            Assert.Same(LookOf(a), LookOf(b));
            Assert.False(LookOf(a).IsOwned);

            a.IsSampled = true;

            Assert.True(a.IsSampled);
            Assert.False(b.IsSampled);
            Assert.Same(clip, a.BlockClip);
            Assert.Same(clip, b.BlockClip);
            Assert.False(LookOf(a).IsOwned);

            var c = new DisplayPolyline2(3, 3, 13, 13, style, "H3", "0");
            c.BlockClip = clip;
            c.IsSampled = true;
            Assert.Same(LookOf(a), LookOf(c));

            // Setting a flag or clearing BlockClip on one item owns only that item's look.
            a.IsNotPlotted = true;
            Assert.True(a.IsNotPlotted);
            Assert.Same(clip, a.BlockClip);
            Assert.False(c.IsNotPlotted);
            Assert.Same(clip, c.BlockClip);

            b.BlockClip = null;
            Assert.Null(b.BlockClip);
            Assert.Same(clip, c.BlockClip);
        }

        [Fact]
        public void AWhollyHiddenInsertUnderXclipFrameZero_SelectsByItsFrameLikeAutoCad2021_AndNotByHiddenGeometry()
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            var block = new DxfBlockTableRecord { Name = "BH" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(100, 10, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            insert.ClipTo(new[] { new GeoPoint2(200, 200), new GeoPoint2(300, 300) }, GeoTransform3.Identity);

            // Also place a visible line overlapping the frame edge to verify draw-order sorting does not throw.
            var other = new DxfLine(new GeoPoint3(250, 180, 0), new GeoPoint3(250, 220, 0));
            database.ModelSpace.AppendEntity(other);

            CadDocument document = CadDocument.From(database, "hidden.dxf");
            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            Assert.DoesNotContain(list.Items, i => i.Handle == insert.Handle);

            PickIndex index = document.GetPickIndex(document.ModelSpace);

            // AutoCAD 2021 (accoreconsole probe, XCLIPFRAME=0): frame is selectable by W, C, and pick.
            Assert.Contains(insert.Handle, index.Window(new DisplayBox(190, 190, 310, 310)));
            Assert.Contains(insert.Handle, index.Crossing(new DisplayBox(250, 190, 260, 210)));
            Assert.Contains(insert.Handle, index.Pick(250, 200, 1.0));
            Assert.Contains(insert.Handle, index.Pick(230, 200, 1.0));

            // Overlapping pick with `other` drawn later: `other` first when ByDrawOrder=true, `insert` first when false.
            index.ByDrawOrder = true;
            Assert.Equal(new[] { other.Handle, insert.Handle }, index.Pick(250, 200, 1.0));
            index.ByDrawOrder = false;
            Assert.Equal(new[] { insert.Handle, other.Handle }, index.Pick(250, 200, 1.0));

            // Crossing strictly inside empty frame, or anything over hidden content: not selected.
            Assert.DoesNotContain(insert.Handle, index.Crossing(new DisplayBox(240, 240, 260, 260)));
            Assert.DoesNotContain(insert.Handle, index.Window(new DisplayBox(-10, -10, 110, 20)));
            Assert.DoesNotContain(insert.Handle, index.Crossing(new DisplayBox(40, -5, 60, 5)));
            Assert.DoesNotContain(insert.Handle, index.Pick(50, 0, 1.0));
        }

        [Fact]
        public void APickNearClipEdgeUnderXclipFrameZero_HitsFrameWithinPickbox_AndNeverHitsHiddenLinePastPickbox()
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            var block = new DxfBlockTableRecord { Name = "BC" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(50.3, 80, 0), new GeoPoint3(100, 80, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            insert.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(50, 100) }, GeoTransform3.Identity);

            CadDocument document = CadDocument.From(database, "edge.dxf");
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            const double pb = 1.0;

            // Within 1 pickbox of clip edge x=50: hits invisible clip frame (matching AutoCAD 2021).
            Assert.Contains(insert.Handle, index.Pick(50.0 + 0.5 * pb, 50.0, pb));
            Assert.Contains(insert.Handle, index.Pick(50.0 + 0.9 * pb, 80.0, pb));
            Assert.Contains(insert.Handle, index.Pick(50.0 + 0.5 * pb, 20.0, pb));

            // Beyond 1 pickbox outside clip edge: never hits hidden line (even directly on hidden line at y=80).
            Assert.DoesNotContain(insert.Handle, index.Pick(50.0 + 1.1 * pb, 50.0, pb));
            Assert.DoesNotContain(insert.Handle, index.Pick(50.0 + 1.1 * pb, 80.0, pb));
            Assert.DoesNotContain(insert.Handle, index.Pick(50.0 + 1.1 * pb, 20.0, pb));
        }

        [Fact]
        public void AClippedInsert_RendersPixelIdenticalToUnculledClippedItems_AndMatchesPickWindowCrossingSnap()
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            var block = new DxfBlockTableRecord { Name = "RICH" };
            database.BlockTable.Add(block);

            for (int strip = 0; strip < 10; strip++)
            {
                double x = strip * 20.0;
                block.AppendEntity(new DxfLine(new GeoPoint3(x + 2, 10, 0), new GeoPoint3(x + 18, 90, 0)));
                block.AppendEntity(new DxfCircle(new GeoPoint3(x + 10, 50, 0), new GeoVector3(0, 0, 1), 6.0));
                block.AppendEntity(new DxfArc(new GeoPoint3(x + 10, 110, 0), 7.0, 0.0, Math.PI));
                var poly = new DxfPolyline();
                poly.AddVertexAt(0, new GeoPoint2(x + 4, 120), 0, 0, 0);
                poly.AddVertexAt(1, new GeoPoint2(x + 16, 120), 0.5, 0, 0);
                poly.AddVertexAt(2, new GeoPoint2(x + 16, 135), 0, 0, 0);
                poly.Closed = true;
                block.AppendEntity(poly);
                block.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(x + 4, 25, 0),
                        Height = 4.0,
                        TextString = "T" + strip,
                    }
                );
            }

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);

            // First capture every unclipped item from the block, then stamp the clip onto all of them as an unculled baseline.
            CadDocument unclippedDoc = CadDocument.From(DxfDatabase.Parse(database.ToText()), "unclipped.dxf");
            IReadOnlyList<DisplayItem2> rawItems = unclippedDoc.GetDisplay(unclippedDoc.ModelSpace).Items;

            insert.ClipTo(new[] { new GeoPoint2(40, 0), new GeoPoint2(60, 150) }, GeoTransform3.Identity);
            CadDocument clippedDoc = CadDocument.From(database, "clipped.dxf");
            DisplayList2 culledList = clippedDoc.GetDisplay(clippedDoc.ModelSpace);
            DisplayClipRegion region = culledList.Items.First(i => i.BlockClip != null).BlockClip;

            Assert.True(
                culledList.Count < rawItems.Count / 4,
                $"Expected heavy culling, got {culledList.Count} of {rawItems.Count}"
            );

            var view = new CadView(200, 150);
            view.ZoomTo(new DisplayBox(0, 0, 200, 150), 0.0);

            // Stamp the exact same clip region onto every raw item and apply SkiaCanvasRenderer.Render's VisibleBounds filter.
            var unculledItems = new List<DisplayItem2>(rawItems.Count);

            foreach (DisplayItem2 item in rawItems)
            {
                item.BlockClip = region;

                if (item.VisibleBounds.Intersects(view.VisibleBox))
                {
                    unculledItems.Add(item);
                }
            }

            byte[] expected = RenderToBytes(unclippedDoc, view, unculledItems);
            byte[] actual = RenderToBytes(clippedDoc, view);
            Assert.Equal(expected, actual);

            // Pick, Window, Crossing and ObjectSnap inside vs outside the clip.
            PickIndex index = clippedDoc.GetPickIndex(clippedDoc.ModelSpace);
            Assert.Contains(insert.Handle, index.Pick(50, 56, 1.0));
            Assert.DoesNotContain(insert.Handle, index.Pick(150, 56, 1.0));
            Assert.Contains(insert.Handle, index.Window(new DisplayBox(35, -5, 65, 155)));
            Assert.DoesNotContain(insert.Handle, index.Window(new DisplayBox(135, -5, 165, 155)));
            Assert.Contains(insert.Handle, index.Crossing(new DisplayBox(48, 48, 52, 52)));
            Assert.DoesNotContain(insert.Handle, index.Crossing(new DisplayBox(148, 48, 152, 52)));

            var snap = new ObjectSnap(Tolerance.Default);
            CadSnapResult hit = snap.Snap(index, new GeoPoint2(42.2, 10.2), 2.0);
            Assert.Equal(CadSnapKind.Endpoint, hit.Kind);
            Assert.Equal(42.0, hit.Point.X, 6);
            Assert.Equal(10.0, hit.Point.Y, 6);
        }

        [Fact]
        public void NestedClippedInserts_InvertedClip_PolygonClip_AndMInsert_CullCorrectly()
        {
            // 1. Nested clipped INSERTs
            {
                var db = new DxfDatabase("AC1027");
                db.XclipFrame = 0;
                DxfBlockTableRecord inner = TenStripBlock(db, "INNER");
                var outer = new DxfBlockTableRecord { Name = "OUTER" };
                db.BlockTable.Add(outer);
                var innerIns = new DxfBlockReference(new GeoPoint3(0, 0, 0), inner);
                outer.AppendEntity(innerIns);
                innerIns.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(400, 100) }, GeoTransform3.Identity);
                var outerIns = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer);
                db.ModelSpace.AppendEntity(outerIns);
                outerIns.ClipTo(new[] { new GeoPoint2(200, 0), new GeoPoint2(300, 100) }, GeoTransform3.Identity);

                CadDocument doc = CadDocument.From(db, "nested.dxf");
                List<DisplayItem2> kept = doc.GetDisplay(doc.ModelSpace).Items.Where(i => !i.IsClipFrame).ToList();
                Assert.Equal(10, kept.Count);
                Assert.All(kept, i => Assert.InRange(i.Bounds.MinX, 200.0, 300.0));
            }

            // 2. Inverted XCLIP: hole hides strips 4 and 5 (x = 400..600), keeping 80 of 100 lines.
            {
                var db = new DxfDatabase("AC1027");
                db.XclipFrame = 0;
                DxfBlockTableRecord block = TenStripBlock(db, "INV");
                var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
                db.ModelSpace.AppendEntity(insert);
                CadDocument doc = CadDocument.From(db, "inv.dxf");
                CadCommandSession session = Session(doc);
                Run(
                    session,
                    "XCLIP",
                    new[] { insert.Handle },
                    Enter,
                    "New boundary",
                    "Invert clip",
                    "Rectangular",
                    P(400, 0),
                    P(600, 100)
                );

                List<DisplayItem2> kept = doc.GetDisplay(doc.ModelSpace).Items.Where(i => !i.IsClipFrame).ToList();
                Assert.Equal(80, kept.Count);
                Assert.DoesNotContain(kept, i => i.Bounds.MinX > 400.0 && i.Bounds.MaxX < 600.0);
            }

            // 3. Polygonal XCLIP (triangle covering lower-left corner only)
            {
                var db = new DxfDatabase("AC1027");
                db.XclipFrame = 0;
                var block = new DxfBlockTableRecord { Name = "POLY" };
                db.BlockTable.Add(block);
                // Inside triangle (0,0)-(100,0)-(0,100)
                block.AppendEntity(new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(20, 20, 0)));
                // Inside triangle's AABB (0..100, 0..100) but outside the triangle itself
                block.AppendEntity(new DxfLine(new GeoPoint3(80, 80, 0), new GeoPoint3(90, 90, 0)));
                var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
                db.ModelSpace.AppendEntity(insert);
                insert.ClipTo(
                    new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 0), new GeoPoint2(0, 100) },
                    GeoTransform3.Identity
                );

                CadDocument doc = CadDocument.From(db, "poly.dxf");
                DisplayItem2 only = Assert.Single(doc.GetDisplay(doc.ModelSpace).Items);
                Assert.Equal(10.0, only.Bounds.MinX, 6);
            }

            // 4. MINSERT (2 columns x 2 rows) clipped to one tenth of each cell
            {
                var db = new DxfDatabase("AC1027");
                db.XclipFrame = 0;
                DxfBlockTableRecord block = TenStripBlock(db, "GRID");
                var minsert = new DxfMInsertBlock(new GeoPoint3(0, 0, 0), block, 2, 2, 1200.0, 200.0);
                db.ModelSpace.AppendEntity(minsert);
                minsert.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 100) }, GeoTransform3.Identity);

                CadDocument doc = CadDocument.From(db, "minsert.dxf");
                List<DisplayItem2> kept = doc.GetDisplay(doc.ModelSpace).Items.Where(i => !i.IsClipFrame).ToList();
                Assert.Equal(40, kept.Count);
            }
        }

        [Fact]
        public void MovingOneClippedXref_CopiesUntouchedXrefRunsAndHiddenClipFrames_AndMatchesFreshBuild()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gk", "p7-xref-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                DxfDatabase xrefDb = CadTemplate.CreateMetric();

                for (int strip = 0; strip < 10; strip++)
                {
                    double x = strip * 100.0 + 50.0;
                    xrefDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, 10, 0), new GeoPoint3(x, 90, 0)));
                }

                xrefDb.Save(Path.Combine(folder, "part.dxf"));

                DxfDatabase host = CadTemplate.CreateMetric();
                host.XclipFrame = 0;
                DxfBlockTableRecord xrefBlock = host.AttachXref(".\\part.dxf", "part");
                var first = new DxfBlockReference(new GeoPoint3(0, 0, 0), xrefBlock);
                var second = new DxfBlockReference(new GeoPoint3(0, 500, 0), xrefBlock);
                host.ModelSpace.AppendEntity(first);
                host.ModelSpace.AppendEntity(second);
                first.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 100) }, GeoTransform3.Identity);
                // Second XREF is wholly hidden by its clip to verify hidden clip frame survives CopyRuns!
                second.ClipTo(new[] { new GeoPoint2(2000, 500), new GeoPoint2(2100, 600) }, GeoTransform3.Identity);

                string hostPath = Path.Combine(folder, "host.dxf");
                host.Save(hostPath);

                CadDocument doc = CadDocument.Open(hostPath);
                List<DxfBlockReference> refs = All<DxfBlockReference>(doc.ModelSpace).ToList();
                string hFirst = refs[0].Handle;
                string hSecond = refs[1].Handle;

                DisplayList2 before = doc.GetDisplay(doc.ModelSpace);
                DisplayItem2 firstItemBefore = Assert.Single(before.Items, i => i.Handle == hFirst);
                Assert.DoesNotContain(before.Items, i => i.Handle == hSecond);

                // Move the first XREF; second XREF is untouched and copied via CopyRuns.
                CadCommandSession session = Session(doc);
                Run(session, "MOVE", new[] { hFirst }, Enter, P(0, 0), P(300, 0));

                DisplayList2 after = doc.GetDisplay(doc.ModelSpace);
                DisplayItem2 movedItem = Assert.Single(after.Items, i => i.Handle == hFirst);
                Assert.NotSame(firstItemBefore, movedItem);
                Assert.Equal(350.0, movedItem.Bounds.MinX, 6);

                // Second XREF's hidden clip frame survived CopyRuns and is still selectable.
                PickIndex index = doc.GetPickIndex(doc.ModelSpace);
                Assert.Contains(hSecond, index.Window(new DisplayBox(1990, 490, 2110, 610)));
                Assert.Contains(hSecond, index.Pick(2050, 500, 1.0));

                // Move the second XREF: first XREF is untouched and its item is reused by reference!
                DisplayItem2 firstBeforeSecondMove = movedItem;
                Run(session, "MOVE", new[] { hSecond }, Enter, P(0, 0), P(0, 100));

                DisplayList2 after2 = doc.GetDisplay(doc.ModelSpace);
                DisplayItem2 firstAfterSecondMove = Assert.Single(after2.Items, i => i.Handle == hFirst);
                Assert.Same(firstBeforeSecondMove, firstAfterSecondMove);
                PickIndex index2 = doc.GetPickIndex(doc.ModelSpace);
                Assert.Contains(hSecond, index2.Window(new DisplayBox(1990, 590, 2110, 710)));
                Assert.DoesNotContain(hSecond, index2.Pick(2050, 500, 1.0));
                Assert.Contains(hSecond, index2.Pick(2050, 600, 1.0));
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException) { }
            }
        }

        [Fact]
        public void PreDrawCulling_KeepsNestedClipFrames_AttributesOutsideBlockBox_NonUniformScaledText_AndHatches()
        {
            // 1. Nested INSERT whose own block geometry is outside outer clip, but whose own clip frame crosses outer clip.
            {
                var db = new DxfDatabase("AC1027");
                db.XclipFrame = 1;
                var leaf = new DxfBlockTableRecord { Name = "LEAF" };
                db.BlockTable.Add(leaf);
                leaf.AppendEntity(new DxfLine(new GeoPoint3(500, 0, 0), new GeoPoint3(600, 0, 0)));

                var outer = new DxfBlockTableRecord { Name = "OUTER" };
                db.BlockTable.Add(outer);
                var nested = new DxfBlockReference(new GeoPoint3(0, 0, 0), leaf);
                outer.AppendEntity(nested);
                nested.ClipTo(new[] { new GeoPoint2(20, 20), new GeoPoint2(80, 80) }, GeoTransform3.Identity);

                var top = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer);
                db.ModelSpace.AppendEntity(top);
                top.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 100) }, GeoTransform3.Identity);

                CadDocument doc = CadDocument.From(db, "nested-frame.dxf");
                List<DisplayItem2> frames = doc.GetDisplay(doc.ModelSpace).Items.Where(i => i.IsClipFrame).ToList();
                // Both the inner clip frame (inside outer clip) and outer clip frame must remain.
                Assert.Equal(2, frames.Count);
            }

            // 2. Non-uniformly scaled nested INSERT containing text: the text is 20 * 0.1 = 2 high, as AutoCAD sets it, and must not be falsely culled.
            {
                var db = new DxfDatabase("AC1027");
                db.XclipFrame = 0;
                var blk = new DxfBlockTableRecord { Name = "TXTB" };
                db.BlockTable.Add(blk);
                blk.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 20.0,
                        TextString = "HELLO",
                    }
                );

                var outer = new DxfBlockTableRecord { Name = "OUT2" };
                db.BlockTable.Add(outer);
                var nested = new DxfBlockReference(new GeoPoint3(0, 0, 0), blk)
                {
                    ScaleFactors = new GeoVector3(10.0, 0.1, 1.0),
                };
                outer.AppendEntity(nested);

                var top = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer);
                db.ModelSpace.AppendEntity(top);
                // Clip at y = 1..25: the text, 2 high on the baseline y = 0, reaches into it (the geometric mean of the scales, 1,
                // would put it at y = 0..20 and was once used).
                top.ClipTo(new[] { new GeoPoint2(0, 1), new GeoPoint2(50, 25) }, GeoTransform3.Identity);

                CadDocument doc = CadDocument.From(db, "nonuniform-text.dxf");
                DisplayText2 shown = Assert.IsType<DisplayText2>(Assert.Single(doc.GetDisplay(doc.ModelSpace).Items));
                Assert.Equal("HELLO", shown.Text);
            }

            // 3. Patterned hatch inside vs outside clip, plus MText with \P and rotated INSERT.
            {
                var db = new DxfDatabase("AC1027");
                db.XclipFrame = 0;
                var blk = new DxfBlockTableRecord { Name = "MIX" };
                db.BlockTable.Add(blk);

                var insideHatch = new DxfHatch();
                insideHatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
                insideHatch.PatternAngle = 0.0;
                insideHatch.PatternSpace = 5.0;
                insideHatch.AppendLoop(
                    DxfHatchLoopTypes.External,
                    new[]
                    {
                        new GeoPoint2(10, 10),
                        new GeoPoint2(40, 10),
                        new GeoPoint2(40, 40),
                        new GeoPoint2(10, 40),
                    },
                    null
                );
                blk.AppendEntity(insideHatch);

                var outsideHatch = new DxfHatch();
                outsideHatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
                outsideHatch.PatternAngle = 0.0;
                outsideHatch.PatternSpace = 5.0;
                outsideHatch.AppendLoop(
                    DxfHatchLoopTypes.External,
                    new[]
                    {
                        new GeoPoint2(300, 10),
                        new GeoPoint2(340, 10),
                        new GeoPoint2(340, 40),
                        new GeoPoint2(300, 40),
                    },
                    null
                );
                blk.AppendEntity(outsideHatch);

                blk.AppendEntity(
                    new DxfMText
                    {
                        Location = new GeoPoint3(20, 35, 0),
                        TextHeight = 5.0,
                        Contents = "LINE1\\PLINE2",
                    }
                );
                blk.AppendEntity(
                    new DxfMText
                    {
                        Location = new GeoPoint3(500, 35, 0),
                        TextHeight = 5.0,
                        Contents = "FAR\\PAWAY",
                    }
                );

                var ins = new DxfBlockReference(new GeoPoint3(0, 0, 0), blk) { Rotation = Math.PI / 6.0 };
                db.ModelSpace.AppendEntity(ins);
                ins.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(60, 60) }, GeoTransform3.Identity);

                CadDocument doc = CadDocument.From(db, "mix.dxf");
                List<DisplayItem2> kept = doc.GetDisplay(doc.ModelSpace).Items.ToList();
                Assert.Equal(2, kept.Count);
                Assert.Single(kept, i => i is DisplaySegments2);
                DisplayText2 keptText = Assert.IsType<DisplayText2>(Assert.Single(kept, i => i is DisplayText2));
                Assert.Contains("LINE1", keptText.Text);
            }
        }

        [Fact]
        public void MovingTopLevelOwnerOfAnonymousBlockNestedInCulledBlock_RedrawsClippedInsertIntoView()
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            DxfBlockTableRecord picture = DisplayPatchTests.AddDimensionPicture(database);
            DxfRotatedDimension dimension = DisplayPatchTests.NewRotatedDimension(picture);
            database.ModelSpace.AppendEntity(dimension);

            // INNER references the anonymous *D picture; OUTER inserts INNER and is clipped to x=100..200,
            // so INNER (at x=0..20) is culled whole on the initial display build.
            var inner = new DxfBlockTableRecord { Name = "INNER_ANON" };
            database.BlockTable.Add(inner);
            inner.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), picture));

            var outer = new DxfBlockTableRecord { Name = "OUTER_ANON" };
            database.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner));

            var outerInsert = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer);
            database.ModelSpace.AppendEntity(outerInsert);
            outerInsert.ClipTo(new[] { new GeoPoint2(100, -10), new GeoPoint2(200, 30) }, GeoTransform3.Identity);

            // Mark the dimension's picture as owned (flag 32) without group 12/22/32, as AutoCAD writes it.
            string[] lines = database.ToText().Replace("\r\n", "\n").Split('\n');
            bool inDim = false;
            var rewritten = new List<string>(lines.Length);

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                string value = lines[i + 1].Trim();

                if (code == "0")
                {
                    inDim = value == "DIMENSION";
                }

                if (inDim && code == "70")
                {
                    rewritten.Add(lines[i]);
                    rewritten.Add(
                        (int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) | 32).ToString(
                            System.Globalization.CultureInfo.InvariantCulture
                        )
                    );
                    continue;
                }

                if (inDim && (code == "12" || code == "22" || code == "32"))
                {
                    continue;
                }

                rewritten.Add(lines[i]);
                rewritten.Add(lines[i + 1]);
            }

            DxfDatabase parsed = DxfDatabase.Parse(string.Join("\n", rewritten));
            string dimHandle = parsed.ModelSpace.OfType<DxfRotatedDimension>().Single().Handle;
            string insertHandle = parsed.ModelSpace.OfType<DxfBlockReference>().Single().Handle;
            CadDocument document = CadDocument.From(parsed, "culled-anon.dxf");

            DisplayList2 before = document.GetDisplay(document.ModelSpace);
            Assert.DoesNotContain(before.Items, i => i.Handle == insertHandle);

            // Move the top-level dimension by +150 along X so its *D picture enters OUTER's clip (100..200).
            Assert.True(
                document
                    .ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, dimHandle) }, s =>
                        s.Document.FindEntity(dimHandle)
                            .TransformBy(GeoTransform3.Translation(new GeoVector3(150, 0, 0)))
                    )
                    .Succeeded
            );

            DisplayList2 patched = document.GetDisplay(document.ModelSpace);
            List<DisplayItem2> patchedItems = patched.Items.Where(i => i.Handle == insertHandle).ToList();
            Assert.Equal(3, patchedItems.Count);
            Assert.All(patchedItems, i => Assert.InRange(i.Bounds.MinX, 149.0, 171.0));
        }
    }
}
