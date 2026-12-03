using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The canvas draws a clipped block reference (XCLIP) in runs, the clip put on once for the items that share it, and shows
    /// only what the view can see of it: a run of items is the same picture, pixel for pixel, as each item drawn under its own
    /// clip, a highlight leaves out what lies off the view inside its clip, and one under half a pixel is a dot.
    /// </summary>
    public class XClipSpeedTests
    {
        private static readonly DxfColor Red = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);

        private static CadView PixelView()
        {
            var view = new CadView(200, 150);
            view.ZoomTo(new DisplayBox(0, 0, 200, 150), 0.0);
            return view;
        }

        /// <summary>The options of a highlight that reads as the drawing does: the selection colour is the red of the lines and a selected line is as wide as any.</summary>
        private static CanvasOptions Plain() => new CanvasOptions { SelectionColor = 0xFF0000, SelectedLineWidth = 1f };

        private static T Red_<T>(T entity)
            where T : DxfEntity
        {
            entity.Color = Red;
            return entity;
        }

        /// <summary>A block of two long lines, a circle of radius 30 and one of radius 22, spread over the 200 by 150 view.</summary>
        private static DxfBlockTableRecord Block(DxfDatabase database, string name, double shift)
        {
            var block = new DxfBlockTableRecord { Name = name };
            database.BlockTable.Add(block);
            block.AppendEntity(
                Red_(new DxfLine(new GeoPoint3(5 + shift, 12.5, 0), new GeoPoint3(195 - shift, 137.5, 0)))
            );
            block.AppendEntity(
                Red_(new DxfLine(new GeoPoint3(8.5, 140 - shift, 0), new GeoPoint3(190.5, 9.5 + shift, 0)))
            );
            block.AppendEntity(
                Red_(new DxfCircle(new GeoPoint3(70.3 + shift, 62.7, 0), new GeoVector3(0, 0, 1), 30.0))
            );
            block.AppendEntity(
                Red_(new DxfCircle(new GeoPoint3(131.1, 88.9 - shift, 0), new GeoVector3(0, 0, 1), 22.0))
            );
            return block;
        }

        /// <summary>
        /// Entities in this order: block A clipped to a rectangle, a plain line, block B clipped to a triangle, a plain line,
        /// block A again clipped to another rectangle, block B again clipped to the same triangle's other half.
        /// </summary>
        private static CadDocument Interleaved(out List<string> handles, bool clipped = true)
        {
            void Clip(DxfBlockReference insert, params GeoPoint2[] ring)
            {
                if (clipped)
                {
                    insert.ClipTo(ring, GeoTransform3.Identity);
                }
            }

            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            DxfBlockTableRecord a = Block(database, "A", 0.0);
            DxfBlockTableRecord b = Block(database, "B", 17.3);
            var entities = new List<DxfEntity>();

            var first = new DxfBlockReference(new GeoPoint3(0, 0, 0), a);
            database.ModelSpace.AppendEntity(first);
            Clip(first, new GeoPoint2(23.4, 17.3), new GeoPoint2(104.7, 88.2));
            entities.Add(first);

            var line1 = Red_(new DxfLine(new GeoPoint3(2, 140, 0), new GeoPoint3(198, 12, 0)));
            database.ModelSpace.AppendEntity(line1);
            entities.Add(line1);

            var second = new DxfBlockReference(new GeoPoint3(0, 0, 0), b);
            database.ModelSpace.AppendEntity(second);
            Clip(second, new GeoPoint2(60.5, 30.2), new GeoPoint2(180.3, 40.7), new GeoPoint2(120.1, 130.9));
            entities.Add(second);

            var line2 = Red_(new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(190, 140, 0)));
            database.ModelSpace.AppendEntity(line2);
            entities.Add(line2);

            var third = new DxfBlockReference(new GeoPoint3(0, 0, 0), a);
            database.ModelSpace.AppendEntity(third);
            Clip(third, new GeoPoint2(90.2, 50.6), new GeoPoint2(170.4, 120.9));
            entities.Add(third);

            var fourth = new DxfBlockReference(new GeoPoint3(0, 0, 0), b);
            database.ModelSpace.AppendEntity(fourth);
            Clip(fourth, new GeoPoint2(20.5, 20.2), new GeoPoint2(70.3, 25.7), new GeoPoint2(40.1, 100.9));
            entities.Add(fourth);

            handles = entities.Select(e => e.Handle).ToList();
            return CadDocument.From(database, "runs.dxf");
        }

        private static byte[] Pixels(SKBitmap bitmap) => bitmap.Bytes;

        /// <summary>The list drawn by the scene, each item under its own clip: <see cref="SkiaCanvasRenderer.RenderItems"/> draws one item at a time.</summary>
        private static byte[] PerItem(CadDocument document, CanvasOptions options)
        {
            var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul);

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderItems(
                    canvas,
                    document,
                    document.ModelSpace,
                    PixelView(),
                    options,
                    document.GetDisplay(document.ModelSpace).Items
                );
            }

            return Pixels(bitmap);
        }

        private static int Lit(byte[] pixels, int x0, int y0, int x1, int y1)
        {
            int count = 0;

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    int at = 4 * (y * 200 + x);

                    if (pixels[at] > 20 || pixels[at + 1] > 20 || pixels[at + 2] > 20)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        [Fact]
        public void ClippedItemsBetweenPlainOnes_DrawnInRuns_ArePixelForPixelThoseDrawnEachUnderItsOwnClip()
        {
            CadDocument document = Interleaved(out _);
            var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul);

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.Render(canvas, document, document.ModelSpace, PixelView(), Plain());
            }

            byte[] expected = PerItem(document, Plain());
            Assert.Equal(expected, Pixels(bitmap));

            // The picture is not empty and the clips are at work: inside the first rectangle lines show, left of it only the
            // plain line does.
            Assert.True(Lit(expected, 30, 150 - 80, 100, 150 - 20) > 100);
            Assert.True(
                Lit(expected, 0, 0, 199, 149) < Lit(PerItem(Interleaved(out _, false), Plain()), 0, 0, 199, 149)
            );
        }

        [Fact]
        public void TheHighlightOfClippedEntitiesBetweenPlainOnes_IsPixelForPixelTheItemsDrawnEachUnderItsOwnClip()
        {
            CadDocument document = Interleaved(out List<string> handles);
            var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul);

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderHighlight(canvas, document, document.ModelSpace, PixelView(), Plain(), handles, false);
            }

            Assert.Equal(PerItem(document, Plain()), Pixels(bitmap));
        }

        /// <summary>A block of 3 828 short lines, 66 columns 3 apart by 58 rows 2.5 apart, inserted twice, each clipped to its own rectangle, a long line between. With withDots, a circle too small to see on each line, in the block between the lines. The rectangles' edges run through the middle of the gaps between the lines, more than a pixel from any: an item wholly outside a clip's box is left out, and its half line width reaching in is a shade the clip alone would keep.</summary>
        private static CadDocument Thousands(out List<string> handles, bool withDots = false)
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            var block = new DxfBlockTableRecord { Name = "GRID" };
            database.BlockTable.Add(block);

            for (int column = 0; column < 66; column++)
            {
                for (int row = 0; row < 58; row++)
                {
                    double x = 1.1 + 3.0 * column;
                    double y = 1.3 + 2.5 * row;
                    block.AppendEntity(Red_(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 1.0, y + 0.8, 0))));

                    if (withDots)
                    {
                        block.AppendEntity(
                            Red_(new DxfCircle(new GeoPoint3(x + 0.5, y + 0.4, 0), new GeoVector3(0, 0, 1), 0.1))
                        );
                    }
                }
            }

            var first = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(first);
            first.ClipTo(new[] { new GeoPoint2(6.1, 7.95), new GeoPoint2(183.1, 127.95) }, GeoTransform3.Identity);
            var line = Red_(new DxfLine(new GeoPoint3(2, 140, 0), new GeoPoint3(198, 12, 0)));
            database.ModelSpace.AppendEntity(line);
            var second = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(second);
            second.ClipTo(new[] { new GeoPoint2(18.1, 22.95), new GeoPoint2(195.1, 142.95) }, GeoTransform3.Identity);
            handles = new List<string> { first.Handle, line.Handle, second.Handle };
            return CadDocument.From(database, "thousands.dxf");
        }

        [Fact]
        public void TheHighlightOfThousandsOfClippedItems_DrawnBySeveralThreads_IsPixelForPixelTheItemsDrawnEachUnderItsOwnClip()
        {
            CadDocument document = Thousands(out List<string> handles);
            byte[] expected = PerItem(document, Plain());

            // Over 4 000 items (5 664) are drawn by threads, each its own run of clips: the same picture.
            var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul);

            using (var canvas = new SKCanvas(bitmap))
            using (SKPixmap pixels = bitmap.PeekPixels())
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderHighlight(
                    canvas,
                    document,
                    document.ModelSpace,
                    PixelView(),
                    Plain(),
                    handles,
                    false,
                    pixels
                );
            }

            Assert.Equal(expected, Pixels(bitmap));
        }

        [Fact]
        public void TheHighlightOfThousandsOfItemsWithDots_DrawnBySeveralThreads_IsPixelForPixelThatOfOneThread()
        {
            CadDocument document = Thousands(out List<string> handles, true);
            byte[] expected = Highlight(document, handles, false);
            Assert.Equal(expected, Highlight(document, handles, true));

            // The dots are there: a circle of the first block, 0.2 pixel across, is one pixel of the colour.
            Assert.True(Lit(expected, 0, 0, 199, 149) > 3000);
        }

        private static byte[] Highlight(CadDocument document, List<string> handles, bool threads)
        {
            var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul);

            using (var canvas = new SKCanvas(bitmap))
            using (SKPixmap pixels = bitmap.PeekPixels())
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderHighlight(
                    canvas,
                    document,
                    document.ModelSpace,
                    PixelView(),
                    Plain(),
                    handles,
                    false,
                    threads ? pixels : null
                );
            }

            return Pixels(bitmap);
        }

        /// <summary>A block of three circles of radius 1 at (30, 30), (150, 100) and (170, 20), 0.2 pixel across at 1 pixel to the unit, clipped to (20, 20) to (100, 80) or not.</summary>
        private static CadDocument TinyCircles(bool clipped)
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            var block = new DxfBlockTableRecord { Name = "TINY" };
            database.BlockTable.Add(block);

            foreach (GeoPoint2 at in new[] { new GeoPoint2(30, 30), new GeoPoint2(150, 100), new GeoPoint2(170, 20) })
            {
                block.AppendEntity(Red_(new DxfCircle(new GeoPoint3(at.X, at.Y, 0), new GeoVector3(0, 0, 1), 0.1)));
            }

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);

            if (clipped)
            {
                insert.ClipTo(new[] { new GeoPoint2(20, 20), new GeoPoint2(100, 80) }, GeoTransform3.Identity);
            }

            return CadDocument.From(database, "tiny.dxf");
        }

        private static byte[] Highlighted(CadDocument document)
        {
            var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul);
            string handle = document.Database.ModelSpace.OfType<DxfBlockReference>().Single().Handle;

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderHighlight(
                    canvas,
                    document,
                    document.ModelSpace,
                    PixelView(),
                    Plain(),
                    new[] { handle },
                    false
                );
            }

            return Pixels(bitmap);
        }

        [Fact]
        public void TheHighlightOfCirclesTooSmallToSee_IsOnePixelEach_NoneWhereTheClipHidesThem()
        {
            // Unclipped each circle is one pixel, where drawn whole a line two pixels wide would light several.
            byte[] whole = Highlighted(TinyCircles(false));
            Assert.Equal(1, Lit(whole, 28, 150 - 32, 32, 150 - 28));
            Assert.Equal(1, Lit(whole, 148, 150 - 102, 152, 150 - 98));
            Assert.Equal(1, Lit(whole, 168, 150 - 22, 172, 150 - 18));

            // Clipped to (20, 20) to (100, 80): the first is in it, the other two outside it.
            byte[] clipped = Highlighted(TinyCircles(true));
            Assert.Equal(1, Lit(clipped, 28, 150 - 32, 32, 150 - 28));
            Assert.Equal(0, Lit(clipped, 148, 150 - 102, 152, 150 - 98));
            Assert.Equal(0, Lit(clipped, 168, 150 - 22, 172, 150 - 18));
        }

        [Fact]
        public void TheItemsAHighlightDraws_LeaveOutThoseWhoseClipIsOffTheView()
        {
            // Block A's lines run across the whole view, but its clip stands at (1000, 1000) to (1100, 1100), off it.
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            DxfBlockTableRecord a = Block(database, "A", 0.0);
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), a);
            database.ModelSpace.AppendEntity(insert);
            insert.ClipTo(new[] { new GeoPoint2(1000, 1000), new GeoPoint2(1100, 1100) }, GeoTransform3.Identity);
            CadDocument document = CadDocument.From(database, "off.dxf");

            Assert.Empty(
                SkiaCanvasRenderer.VisibleItems(document, document.ModelSpace, PixelView(), new[] { insert.Handle })
            );
            Assert.Equal(0, Lit(Highlighted(document), 0, 0, 199, 149));
        }

        /// <summary>
        /// A block of a long line, a circle of radius 0.1 at (50.7, 60.5) and another long line, clipped to (50.45, 20) to
        /// (150, 120): the circle is 0.2 pixel across, in the clip by 0.25 of a pixel, where the edge of the clip covers
        /// the pixel of its dot by 0.55 only.
        /// </summary>
        private static CadDocument DotBesideTheEdgeOfAClip()
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            var block = new DxfBlockTableRecord { Name = "EDGE" };
            database.BlockTable.Add(block);
            block.AppendEntity(Red_(new DxfLine(new GeoPoint3(60, 30, 0), new GeoPoint3(140, 110, 0))));
            block.AppendEntity(Red_(new DxfCircle(new GeoPoint3(50.7, 60.5, 0), new GeoVector3(0, 0, 1), 0.1)));
            block.AppendEntity(Red_(new DxfLine(new GeoPoint3(60, 110, 0), new GeoPoint3(140, 30, 0))));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            insert.ClipTo(new[] { new GeoPoint2(50.45, 20), new GeoPoint2(150, 120) }, GeoTransform3.Identity);
            return CadDocument.From(database, "edge.dxf");
        }

        [Fact]
        public void ADotBetweenTwoItemsOfARun_IsDrawnWholeAsWithoutTheClip_NotShadedByItsEdge()
        {
            CadDocument document = DotBesideTheEdgeOfAClip();
            var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul);

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.Render(canvas, document, document.ModelSpace, PixelView(), Plain());
            }

            // The dot at x 50.7, y 60.5 lands on the pixel (50, 150 - 61 = 89), of the full colour of the circle.
            Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(50, 89));
        }

        [Fact]
        public void ADotBetweenTwoItemsOfAHighlight_IsDrawnWholeAsWithoutTheClip_NotShadedByItsEdge()
        {
            CadDocument document = DotBesideTheEdgeOfAClip();
            Assert.Equal(255, Highlighted(document)[4 * (89 * 200 + 50)]);
        }
    }
}
