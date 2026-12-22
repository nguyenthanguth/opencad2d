using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// How fast a drag of many objects is drawn, offscreen on an STA thread: a drawing of 900 objects, 300 of them texts (100
    /// in a SHX font, 100 in Arial, 100 MTEXT), MOVE taking the first 210 of them (70 texts, all dragged as letters) or all
    /// 900 (the biggest texts get the letters until the budget of outlines is spent, the rest are boxes) and dragging them
    /// over the canvas. A drag must stay smooth: one frame of
    /// the cursor's move, the canvas drawn through WPF's software renderer as a test has no card (8 ms with no command), is
    /// under 70 ms where a card draws it in a few, and the ghost's outlines, made once for the objects, under 100 ms. Measured
    /// on the machine that wrote it, a frame took 22 ms with the 70 texts as letters (10 ms as boxes) and about 30 ms with all 900.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class DragGhostSpeedTests
    {
        private const int Width = 800;
        private const int Height = 600;
        private readonly ITestOutputHelper _output;

        /// <summary>Makes the test class with the output the runner gives it.</summary>
        /// <param name="output">Where a test writes the times it measured.</param>
        public DragGhostSpeedTests(ITestOutputHelper output) => _output = output;

        /// <summary>
        /// A drawing of 600 lines and 300 texts of height 100, in a grid 20 wide: line, line, text by turns, the texts in three
        /// kinds (SHX, Arial, MTEXT) one after another. Gives the handles of every object.
        /// </summary>
        private static DxfDatabase Crowded(out List<string> handles)
        {
            var db = new DxfDatabase("AC1027");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "ARIAL", FileName = "arial.ttf" });
            handles = new List<string>();
            int texts = 0;

            for (int i = 0; i < 900; i++)
            {
                double x = (i % 30) * 300.0;
                double y = (i / 30) * 200.0;
                DxfEntity entity;

                if (i % 3 == 2)
                {
                    string words = "Plan " + texts.ToString(CultureInfo.InvariantCulture) + " text";

                    switch (texts++ % 3)
                    {
                        case 0:
                            entity = new DxfDBText
                            {
                                Position = new GeoPoint3(x, y, 0),
                                Height = 100,
                                TextString = words,
                            };
                            break;
                        case 1:
                            entity = new DxfDBText
                            {
                                Position = new GeoPoint3(x, y, 0),
                                Height = 100,
                                TextString = words,
                                TextStyleName = "ARIAL",
                            };
                            break;
                        default:
                            entity = new DxfMText
                            {
                                Location = new GeoPoint3(x, y, 0),
                                TextHeight = 100,
                                Contents = words,
                            };
                            break;
                    }
                }
                else
                {
                    entity = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 250, y + (i % 3) * 60.0, 0));
                }

                db.ModelSpace.AppendEntity(entity);
                handles.Add(entity.Handle);
            }

            return db;
        }

        private static void OnCanvas(Action<MainViewModel, CadCanvas, List<string>> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        DxfDatabase database = Crowded(out List<string> handles);
                        var model = new MainViewModel();
                        model.Open(folder.Write("crowd.dxf", database));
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
                        canvas.View.ZoomTo(model.Document.GetDisplay(model.Space).Bounds);
                        canvas.RenderNow();
                        test(model, canvas, handles);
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

        /// <summary>The canvas as the screen draws it now: its overlay drawn again, the whole rendered into a bitmap.</summary>
        private static void Frame(CadCanvas canvas, RenderTargetBitmap bitmap)
        {
            canvas.InvalidateVisual();
            canvas.UpdateLayout();
            bitmap.Render(canvas);
        }

        /// <summary>
        /// Times the frames of MOVE dragging the first objects of the drawing: all 900 (300 texts, the biggest as letters up to
        /// the budget, the rest boxes) and the first 210 (70 texts, drawn as letters).
        /// </summary>
        /// <param name="count">How many objects the command takes.</param>
        [Theory]
        [Trait("Category", "Timing")]
        [InlineData(900)]
        [InlineData(210)]
        public void AMoveOfManyObjects_WithManyTexts_DragsInOneFrameUnderSeventyMilliseconds(int count)
        {
            OnCanvas(
                (model, canvas, handles) =>
                {
                    var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
                    Frame(canvas, bitmap);
                    var watch = new Stopwatch();

                    // The drawing alone, as the frame costs with no command.
                    watch.Restart();

                    for (int k = 0; k < 20; k++)
                    {
                        canvas.MoveCursorTo(100.0 + 10.0 * k, 100.0 + 5.0 * k);
                        Frame(canvas, bitmap);
                    }

                    double idle = watch.Elapsed.TotalMilliseconds / 20.0;

                    model.Document.Selection.Set(handles.Take(count).ToArray());
                    model.Execute("MOVE");
                    model.Execute("0,0");

                    canvas.MoveCursorTo(300, 300);
                    watch.Restart();
                    Frame(canvas, bitmap);
                    double first = watch.Elapsed.TotalMilliseconds;

                    // The median of 20 frames; the best of three rounds, so that a stall of a busy machine does not fail the test.
                    double median = double.MaxValue;
                    var frames = new List<double>();

                    for (int round = 0; round < 3; round++)
                    {
                        frames.Clear();

                        for (int k = 0; k < 20; k++)
                        {
                            canvas.MoveCursorTo(300.0 + 10.0 * k, 300.0 + 5.0 * k + round);
                            watch.Restart();
                            Frame(canvas, bitmap);
                            frames.Add(watch.Elapsed.TotalMilliseconds);
                        }

                        frames.Sort();
                        median = Math.Min(median, frames[frames.Count / 2]);
                    }

                    _output.WriteLine(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "idle frame {0:F1} ms, first dragged frame {1:F1} ms, dragged frame median {2:F1} ms, worst {3:F1} ms",
                            idle,
                            first,
                            median,
                            frames[frames.Count - 1]
                        )
                    );

                    // The ghost's own build, the outlines of the 900 objects, made again for each object set.
                    var renderer = new SkiaCanvasRenderer();
                    var ghost = new CadGhost { Letters = t => renderer.LetterRings(t, new CanvasOptions()) };
                    model.Session.PromptChanged += (s, e) => ghost.Follow(model.Session);
                    ghost.Follow(model.Session);
                    watch.Restart();
                    IReadOnlyList<double[]> paths = ghost.Paths(
                        model.Document,
                        model.Space,
                        0.5 / canvas.View.PixelsPerUnit
                    );
                    double build = watch.Elapsed.TotalMilliseconds;
                    _output.WriteLine(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "ghost paths {0} of {1} points, built in {2:F1} ms",
                            paths.Count,
                            paths.Sum(p => p.Length / 2),
                            build
                        )
                    );

                    renderer.Dispose();
                    Assert.True(
                        median < 70.0,
                        "A dragged frame took " + median.ToString("F1", CultureInfo.InvariantCulture) + " ms."
                    );
                    Assert.True(
                        build < 100.0,
                        "The ghost took " + build.ToString("F1", CultureInfo.InvariantCulture) + " ms to outline."
                    );
                }
            );
        }
    }
}
