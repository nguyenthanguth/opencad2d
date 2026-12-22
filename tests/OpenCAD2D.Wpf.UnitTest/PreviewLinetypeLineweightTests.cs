using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The copies a command drags and the entities it previews, drawn as AutoCAD 2021 draws them: with the dashes of their
    /// linetype and, with line weights shown, their width. A DASHED line 300 long moved by MOVE is dragged dashed (15 gaps of
    /// 6.35 on a pattern of 19.05, not a solid line), and a polyline of 0.70 mm is dragged 2.6 pixels wide with LWDISPLAY on,
    /// 1 pixel with it off. Drawn offscreen on an STA thread into a bitmap, the overlay read by its pixels.
    /// </summary>
    public class PreviewLinetypeLineweightTests
    {
        private const int Width = 800;
        private const int Height = 600;

        private static DxfLinetypeTableRecord Dashed()
        {
            var dashed = new DxfLinetypeTableRecord
            {
                Name = "DASHED",
                AsciiDescription = "Dashed",
                NumDashes = 2,
            };
            dashed.SetDashLengthAt(0, 12.7);
            dashed.SetDashLengthAt(1, -6.35);
            dashed.PatternLength = 19.05;
            return dashed;
        }

        private static DxfLine Red(double y, string linetype)
        {
            var line = new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(300, y, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
            };

            if (linetype != null)
            {
                line.Linetype = linetype;
            }

            return line;
        }

        /// <summary>Runs a test on an STA thread with a drawing in a view model and a canvas of 800 by 600 over it, the view 340 by 140 wide.</summary>
        private static void OnCanvas(DxfDatabase database, Action<MainViewModel, CadCanvas> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        var model = new MainViewModel();
                        model.Open(folder.Write("ghost.dxf", database));
                        var canvas = new CadCanvas
                        {
                            Document = model.Document,
                            Space = model.Space,
                            View = model.View,
                            Session = model.Session,
                            Snap = model.Snap,
                        };
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(Width, Height));
                        canvas.Arrange(new Rect(0, 0, Width, Height));
                        canvas.View.ZoomTo(new DisplayBox(-20, -20, 320, 120));
                        canvas.RenderNow();
                        test(model, canvas);
                        canvas.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        /// <summary>How red each pixel of the canvas as the screen shows it is, by row: the red channel over the greater of green and blue.</summary>
        private static int[] Redness(CadCanvas canvas)
        {
            canvas.InvalidateVisual();
            canvas.UpdateLayout();
            var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(canvas);
            var pixels = new int[Width * Height];
            bitmap.CopyPixels(pixels, Width * 4, 0);
            var red = new int[pixels.Length];

            for (int i = 0; i < pixels.Length; i++)
            {
                int r = (pixels[i] >> 16) & 0xFF;
                int g = (pixels[i] >> 8) & 0xFF;
                int b = pixels[i] & 0xFF;
                red[i] = r - Math.Max(g, b);
            }

            return red;
        }

        private const int Lit = 60;

        /// <summary>The gaps along the run of red a horizontal line of the drawing makes on the screen: the stretches with no red between its first and last red pixel, reading the three rows about it.</summary>
        private static int Gaps(CadCanvas canvas, int[] red, double y, double x0, double x1)
        {
            canvas.View.DrawingToPixel(x0, y, out double left, out double row);
            canvas.View.DrawingToPixel(x1, y, out double right, out _);
            int from = (int)Math.Ceiling(left) + 2;
            int to = (int)Math.Floor(right) - 2;
            int gaps = 0;
            bool inGap = false;
            bool seen = false;

            for (int x = from; x <= to; x++)
            {
                bool lit = false;

                for (int dy = -1; dy <= 1; dy++)
                {
                    lit |= red[((int)Math.Round(row) + dy) * Width + x] > Lit;
                }

                if (lit)
                {
                    inGap = false;
                    seen = true;
                }
                else if (seen && !inGap)
                {
                    inGap = true;
                    gaps++;
                }
            }

            return gaps;
        }

        /// <summary>How many rows of red there are above and below a point of the drawing, which a line of one pixel makes 1 or 2.</summary>
        private static int Thickness(CadCanvas canvas, int[] red, double x, double y)
        {
            canvas.View.DrawingToPixel(x, y, out double column, out double row);
            int count = 0;

            for (int dy = -12; dy <= 12; dy++)
            {
                if (red[((int)Math.Round(row) + dy) * Width + (int)Math.Round(column)] > Lit)
                {
                    count++;
                }
            }

            return count;
        }

        private static void Drag(MainViewModel model, CadCanvas canvas, params DxfEntity[] taken)
        {
            model.Document.Selection.Set(taken.Select(e => e.Handle).ToArray());
            model.Execute("MOVE");
            model.Execute("0,0");
            canvas.MoveCursorTo(0, 60);
        }

        /// <summary>A DASHED line and a CONTINUOUS one moved together: the ghost of the first is dashed, 15 stretches of 12.7 and gaps of 6.35 along its 300; the ghost of the second has no gap.</summary>
        [Fact]
        public void AMoveGhost_OfADashedLine_ShowsItsGaps_AndOfAContinuousLine_ShowsNone()
        {
            var db = new DxfDatabase("AC1027");
            db.LinetypeTable.Add(Dashed());
            DxfLine dashed = Red(0, "DASHED");
            DxfLine solid = Red(20, null);
            db.ModelSpace.AppendEntity(dashed);
            db.ModelSpace.AppendEntity(solid);

            OnCanvas(db, (model, canvas) =>
            {
                Drag(model, canvas, dashed, solid);
                int[] red = Redness(canvas);

                // The ghosts lie 60 up: the dashed line at 60, the continuous one at 80.
                Assert.True(Gaps(canvas, red, 60, 0, 300) >= 10, "The dragged DASHED line shows no gaps.");
                Assert.Equal(0, Gaps(canvas, red, 80, 0, 300));
            });
        }

        /// <summary>A line weight of 0.70 mm, which the canvas draws 2.6 pixels wide, is dragged as wide with LWDISPLAY on, and a pixel wide with it off.</summary>
        [Theory]
        [InlineData(true, 3)]
        [InlineData(false, 0)]
        public void AMoveGhost_OfAThickLine_IsAsWideAsTheCanvasDrawsIt_OnlyWithLineWeightsShown(bool shown, int atLeast)
        {
            var db = new DxfDatabase("AC1027");
            DxfLine thick = Red(0, null);
            thick.LineWeight = DxfLineWeight.LineWeight070;
            db.ModelSpace.AppendEntity(thick);

            OnCanvas(db, (model, canvas) =>
            {
                canvas.Options.ShowLineWeights = shown;
                canvas.RenderNow();
                Drag(model, canvas, thick);
                int[] red = Redness(canvas);
                int rows = Thickness(canvas, red, 150, 60);

                if (shown)
                {
                    Assert.True(rows >= atLeast, "The dragged 0.70 mm line is " + rows + " rows of red.");
                }
                else
                {
                    Assert.InRange(rows, 1, 2);
                }
            });
        }

        /// <summary>5 000 DASHED lines 300 long dragged together are 100 000 dashes: the frame is dashed up to the cap, at 40 000, and the lines past it are drawn solid.</summary>
        [Fact]
        public void AMoveGhost_OfManyDashedLines_SpendsNoMoreDashesThanAFrameDraws()
        {
            var db = new DxfDatabase("AC1027");
            db.LinetypeTable.Add(Dashed());
            var handles = new System.Collections.Generic.List<string>();

            for (int i = 0; i < 5000; i++)
            {
                DxfLine line = Red(i % 100 * 0.5, "DASHED");
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            OnCanvas(db, (model, canvas) =>
            {
                model.Document.Selection.Set(handles.ToArray());
                model.Execute("MOVE");
                model.Execute("0,0");
                canvas.MoveCursorTo(0, 60);
                Redness(canvas);

                Assert.InRange(canvas.LastGhostDashesDrawn, 20000.0, CadCanvas.DashesPerFrame);
            });
        }

        /// <summary>
        /// 2 000 DASHED lines 300 long, all through one point, scaled by 50 about it: a dash keeps its length on the screen, so the
        /// frame would have 50 times the dashes of the lines' boxes; the groups of 32 lines (about 500 dashes, 25 000 scaled) fit
        /// the 40 000 of a frame once, and the rest are drawn solid, not the 63 groups an unscaled count lets through.
        /// </summary>
        [Fact]
        public void AScaleGhost_OfManyDashedLines_ChargesTheScaleAgainstTheFramesDashes()
        {
            var db = new DxfDatabase("AC1027");
            db.LinetypeTable.Add(Dashed());
            var handles = new System.Collections.Generic.List<string>();
            var random = new Random(5);

            for (int i = 0; i < 2000; i++)
            {
                double y = 50.0 + random.NextDouble() * 0.4;
                var line = new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(300, y, 0)) { Linetype = "DASHED" };
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            OnCanvas(db, (model, canvas) =>
            {
                model.Snap.Modes = CadSnapModes.None;
                model.Document.Selection.Set(handles.ToArray());
                model.Execute("SCALE");
                model.Execute("150,50");
                canvas.MoveCursorTo(200, 50);
                Redness(canvas);

                Assert.True(canvas.LastGhostFiguresDrawn > 0, "The scaled ghost is not in view.");
                Assert.InRange(canvas.LastGhostFiguresDashed, 1, 3);
                Assert.InRange(canvas.LastGhostDashesDrawn, 0.0, CadCanvas.DashesPerFrame);
            });
        }

        /// <summary>RECTANG with the current linetype DASHED previews its rectangle dashed: the top edge, 300 long, shows its gaps.</summary>
        [Fact]
        public void ARectangPreview_WithTheCurrentLinetypeDashed_ShowsItsGaps()
        {
            var db = new DxfDatabase("AC1027");
            db.LinetypeTable.Add(Dashed());
            db.ModelSpace.AppendEntity(Red(0, null));

            OnCanvas(db, (model, canvas) =>
            {
                model.Execute("CECOLOR");
                model.Execute("1");
                model.Execute("CELTYPE");
                model.Execute("DASHED");
                model.Execute("RECTANG");
                model.Execute("0,20");
                canvas.MoveCursorTo(300, 100);
                int[] red = Redness(canvas);

                Assert.True(Gaps(canvas, red, 100, 0, 300) >= 10, "The previewed rectangle's edge shows no gaps.");
            });
        }

        /// <summary>RECTANG with a current line weight of 0.70 mm previews its rectangle 2.6 pixels wide.</summary>
        [Fact]
        public void ARectangPreview_WithTheCurrentLineWeightSeventy_IsDrawnWide()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(Red(0, null));

            OnCanvas(db, (model, canvas) =>
            {
                canvas.Options.ShowLineWeights = true;
                model.Execute("CECOLOR");
                model.Execute("1");
                model.Execute("CELWEIGHT");
                model.Execute("70");
                model.Execute("RECTANG");
                model.Execute("0,20");
                canvas.MoveCursorTo(300, 100);
                int[] red = Redness(canvas);

                int rows = Thickness(canvas, red, 150, 100);
                Assert.True(rows >= 3, "The previewed rectangle's edge is " + rows + " rows of red.");
            });
        }
    }
}
