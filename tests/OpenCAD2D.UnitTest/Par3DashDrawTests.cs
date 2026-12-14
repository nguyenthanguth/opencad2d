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
    /// What the canvas and the builder do with laid-out dashes that is not a number of AutoCAD's: the ends of a dashed line stay inside the
    /// clip of its block, a highlight on several threads is the highlight of one, the styles of the pieces of long polylines do not use
    /// up the table the lines share, and the words a viewport keeps are those of its last few factors.
    /// </summary>
    public class Par3DashDrawTests
    {
        private static bool Ink(SKColor c) => c.Red >= 64 && c.Green < 32 && c.Blue < 32;

        [Fact]
        public void ADashedLineOfAClippedBlock_DrawsItsEndsOnlyInsideTheClip()
        {
            // 150 long, its first dash and its last made longer where the pattern leaves a gap (0 to 14.68 and 135.33 to 150): those ends
            // lie outside a clip from 40 to 110 and must not show.
            CadDocument document = Par2DashPlacementTests.Document(1.0, "DASHED");
            document.Database.XclipFrame = 0;
            var block = new DxfBlockTableRecord { Name = "DASHEDBLOCK" };
            document.Database.BlockTable.Add(block);
            DxfLine line = Par2DashPlacementTests.Line(0, 50, 150, 50);
            line.Linetype = "DASHED";
            line.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            block.AppendEntity(line);
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            document.Database.ModelSpace.AppendEntity(insert);
            insert.ClipTo(new[] { new GeoPoint2(40, 0), new GeoPoint2(110, 100) }, GeoTransform3.Identity);

            var view = new CadView(1600, 1000);
            view.ZoomTo(new DisplayBox(-10, -5, 160, 105), 0.0);

            DisplayList2 list = document.GetDisplay(document.ModelSpace);

            // As the scene is drawn, and as a list of items is (what a highlight and a preview draw).
            for (int way = 0; way < 2; way++)
            {
                using (var bitmap = new SKBitmap(1600, 1000, SKColorType.Rgba8888, SKAlphaType.Premul))
                using (var canvas = new SKCanvas(bitmap))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    var options = new CanvasOptions { Background = 0, Paper = 0 };
                    canvas.Clear(SKColors.Black);

                    if (way == 0)
                    {
                        renderer.Render(canvas, document, document.ModelSpace, view, options);
                    }
                    else
                    {
                        renderer.RenderItems(canvas, document, document.ModelSpace, view, options, list.Items);
                    }

                    int left = (int)Math.Floor(view.DrawingToScreen.X(40, 50)) - 1;
                    int right = (int)Math.Ceiling(view.DrawingToScreen.X(110, 50)) + 1;
                    int inside = 0;
                    int outside = 0;

                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        for (int y = 0; y < bitmap.Height; y++)
                        {
                            if (!Ink(bitmap.GetPixel(x, y)))
                            {
                                continue;
                            }

                            if (x < left || x > right)
                            {
                                outside++;
                            }
                            else
                            {
                                inside++;
                            }
                        }
                    }

                    Assert.True(inside > 100, "way " + way + ": ink inside the clip " + inside);
                    Assert.True(outside == 0, "way " + way + ": ink outside the clip " + outside);
                }
            }
        }

        [Fact]
        public void ADashedHighlightAcrossTheTilesOfSeveralThreads_IsPixelForPixelTheHighlightOfOneThread()
        {
            // 6 000 short dashed lines each with its pattern laid out to leave its ends drawn on, in rows across a sheet of 1 600 by 1 000
            // pixels, those at the borders of the tiles shared by the threads that draw them.
            CadDocument document = Par2DashPlacementTests.Document(1.0, "DASHED");
            var handles = new List<string>();

            for (int i = 0; i < 6000; i++)
            {
                double x = (i % 100) * 10.0;
                double y = (i / 100) * 10.0 + 0.5 * (i % 7);
                DxfLine line = Par2DashPlacementTests.Line(x, y, x + 9.0 + (i % 11) * 0.37 + 30.0, y + (i % 5) * 0.3);
                line.Linetype = "DASHED";
                line.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + i % 5));
                document.Database.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            // And 300 long ones, from 400 to 900 long, which cross several tiles each.
            for (int i = 0; i < 300; i++)
            {
                double y = 2.0 + i * 2.0;
                DxfLine line = Par2DashPlacementTests.Line(10.0 + (i % 13) * 3.1, y, 400.0 + i * 1.7, y + (i % 3));
                line.Linetype = "DASHED";
                line.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + i % 5));
                document.Database.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            var view = new CadView(1600, 1000);
            view.ZoomTo(list.Bounds);
            var options = new CanvasOptions();

            using (var bitmap = new SKBitmap(1600, 1000))
            using (var canvas = new SKCanvas(bitmap))
            using (SKPixmap pixels = bitmap.PeekPixels())
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.RenderScene(canvas, document, document.ModelSpace, view, options);
                byte[] scene = bitmap.Bytes;
                renderer.RenderHighlight(canvas, document, document.ModelSpace, view, options, handles, false);
                byte[] alone = bitmap.Bytes;
                System.Runtime.InteropServices.Marshal.Copy(scene, 0, bitmap.GetPixels(), scene.Length);
                renderer.RenderHighlight(canvas, document, document.ModelSpace, view, options, handles, false, pixels);
                byte[] together = bitmap.Bytes;

                Assert.NotEqual(scene, alone);
                Assert.Equal(alone, together);
            }
        }

        [Fact]
        public void TheStylesOfThePiecesOfPolylines_DoNotUseUpTheTableTheLinesAfterThemShare()
        {
            // A polyline with an arc and PLINEGEN on is laid out as one stretch of several items, each with a span of its own, so its
            // styles are its own. 10 000 of them, and then 10 000 lines of two lengths one after the other, still have two styles between all the lines.
            CadDocument document = Par2DashPlacementTests.Document(1.0, "DASHED");
            var lines = new HashSet<string>();

            for (int i = 0; i < 10000; i++)
            {
                DxfPolyline polyline = Par2DashPlacementTests.Polyline(
                    false,
                    true,
                    new double[] { 0, i, 40, i, 70, i + 30, 120, i + 30 },
                    new[] { 0.0, 0.6, 0.0, 0.0 }
                );
                polyline.Linetype = "DASHED";
                document.Database.ModelSpace.AppendEntity(polyline);
            }

            for (int i = 0; i < 10000; i++)
            {
                DxfLine line = Par2DashPlacementTests.Line(200, i, (i % 2 == 0 ? 330 : 337), i);
                line.Linetype = "DASHED";
                document.Database.ModelSpace.AppendEntity(line);
                lines.Add(line.Handle);
            }

            DisplayList2 list = new DisplayBuilder(document.Database, document).Build(
                document.Database.ModelSpace,
                true
            );
            DisplayItem2[] pieces = list.Items.Where(i => !lines.Contains(i.Handle)).ToArray();
            DisplayItem2[] straight = list.Items.Where(i => lines.Contains(i.Handle)).ToArray();

            Assert.Equal(10000, straight.Length);
            Assert.Contains(pieces, i => i.Style.Span != null && !i.Style.Span.IsShared);
            Assert.Equal(2, straight.Select(i => i.Style).Distinct().Count());
        }

        [Fact]
        public void TheWordsAViewportKeeps_AreThoseOfItsLastFourFactors()
        {
            var list = new DisplayList2();
            var made = new List<double>();
            Func<double, DisplayList2> words = factor => list.LinetypeTextsAt(factor, () =>
                {
                    made.Add(factor);
                    return new DisplayList2();
                });

            for (int f = 1; f <= 6; f++)
            {
                words(f);
            }

            Assert.Equal(6, made.Count);

            // The last four stay, in whatever order they are asked for again.
            words(3);
            words(6);
            words(4);
            words(5);
            Assert.Equal(6, made.Count);

            // The first two have gone, and asking for one makes it again and sends the least recent of the four away (3: the order
            // of use was 3, 6, 4, 5).
            words(1);
            Assert.Equal(new double[] { 1, 2, 3, 4, 5, 6, 1 }, made);
            words(3);
            Assert.Equal(8, made.Count);
            Assert.Equal(DisplayList2.MostLinetypeTextFactors, 4);
        }
    }
}
