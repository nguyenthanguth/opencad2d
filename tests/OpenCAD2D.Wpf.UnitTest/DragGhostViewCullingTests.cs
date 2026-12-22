using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// View-box culling of the drag ghost: figures whose transformed box misses the visible view are not drawn, while every
    /// visible figure is drawn in the same colour, order and shape (including TrueType letter holes under the non-zero rule
    /// and the base-point rubber band) across MOVE, COPY, ROTATE, SCALE, MIRROR and block INSERT drags.
    /// </summary>
    public class DragGhostViewCullingTests
    {
        private const int Width = 600;
        private const int Height = 450;

        private static void OnSta(Action body)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    body();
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

        private static CadCanvas CreateCanvas(MainViewModel model, DisplayBox viewBox)
        {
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
            model.SetCanvasSize(Width, Height);
            canvas.View.ZoomTo(viewBox);
            model.NotifyViewChangedByUser();
            canvas.RenderNow();
            return canvas;
        }

        private static byte[] RenderPixels(CadCanvas canvas)
        {
            var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            canvas.InvalidateVisual();
            canvas.UpdateLayout();
            bitmap.Render(canvas);
            var pixels = new byte[Width * Height * 4];
            bitmap.CopyPixels(pixels, Width * 4, 0);
            return pixels;
        }

        private static DxfDatabase VisibleAndOptionalCrowd(bool includeOffScreen, out List<string> handles)
        {
            var db = new DxfDatabase("AC1027");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "ARIAL", FileName = "arial.ttf" });
            handles = new List<string>();

            // Visible white and red crossing lines, a long line crossing the view with both ends outside, a green circle,
            // SHX text and TrueType text with letter holes.
            for (int i = 0; i < 6; i++)
            {
                var line = new DxfLine(
                    new GeoPoint3(30.0, 40.0 + 30.0 * i, 0),
                    new GeoPoint3(260.0, 60.0 + 25.0 * i, 0)
                );
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            var crossing = new DxfLine(new GeoPoint3(-2000.0, 140.0, 0), new GeoPoint3(2400.0, 140.0, 0));
            db.ModelSpace.AppendEntity(crossing);
            handles.Add(crossing.Handle);

            for (int i = 0; i < 4; i++)
            {
                var red = new DxfLine(
                    new GeoPoint3(60.0 + 40.0 * i, 30.0, 0),
                    new GeoPoint3(120.0 + 35.0 * i, 240.0, 0)
                )
                {
                    ColorIndex = 1,
                };
                db.ModelSpace.AppendEntity(red);
                handles.Add(red.Handle);
            }

            var circle = new DxfCircle(new GeoPoint3(290, 150, 0), new GeoVector3(0, 0, 1), 40) { ColorIndex = 3 };
            db.ModelSpace.AppendEntity(circle);
            handles.Add(circle.Handle);

            var shx = new DxfDBText
            {
                Position = new GeoPoint3(50, 210, 0),
                Height = 35,
                TextString = "AB",
                ColorIndex = 2,
            };
            db.ModelSpace.AppendEntity(shx);
            handles.Add(shx.Handle);

            var ttf = new DxfDBText
            {
                Position = new GeoPoint3(160, 210, 0),
                Height = 45,
                TextString = "O8B",
                TextStyleName = "ARIAL",
                ColorIndex = 4,
            };
            db.ModelSpace.AppendEntity(ttf);
            handles.Add(ttf.Handle);

            if (includeOffScreen)
            {
                for (int i = 0; i < 2000; i++)
                {
                    double x = 20000.0 + (i % 100) * 80.0;
                    double y = (i / 100) * 80.0;
                    var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 60.0, y + 40.0, 0));
                    db.ModelSpace.AppendEntity(line);
                    handles.Add(line.Handle);
                }

                for (int i = 0; i < 1000; i++)
                {
                    double x = 30000.0 + (i % 50) * 80.0;
                    double y = (i / 50) * 80.0;
                    var red = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 50.0, y + 30.0, 0))
                    {
                        ColorIndex = 1,
                    };
                    db.ModelSpace.AppendEntity(red);
                    handles.Add(red.Handle);
                }

                for (int i = 0; i < 30; i++)
                {
                    var farTtf = new DxfDBText
                    {
                        Position = new GeoPoint3(25000.0 + i * 200.0, 500.0, 0),
                        Height = 45,
                        TextString = "O8B",
                        TextStyleName = "ARIAL",
                        ColorIndex = 4,
                    };
                    db.ModelSpace.AppendEntity(farTtf);
                    handles.Add(farTtf.Handle);
                }
            }

            return db;
        }

        [Fact]
        public void AGhostWithMostFiguresOffScreen_DrawsOnlyTheVisibleOnes_AndPixelsMatchTheVisibleOnlyGhost()
        {
            OnSta(() =>
            {
                var viewBox = new DisplayBox(0, 0, 400, 300);
                using (var folder = new TestFolder())
                {
                    DxfDatabase visibleDb = VisibleAndOptionalCrowd(false, out List<string> visibleHandles);
                    DxfDatabase crowdedDb = VisibleAndOptionalCrowd(true, out List<string> crowdedHandles);

                    var visibleModel = new MainViewModel();
                    var crowdedModel = new MainViewModel();
                    Assert.True(visibleModel.Open(folder.Write("visible.dxf", visibleDb)));
                    Assert.True(crowdedModel.Open(folder.Write("crowded.dxf", crowdedDb)));

                    CadCanvas visibleCanvas = CreateCanvas(visibleModel, viewBox);
                    CadCanvas crowdedCanvas = CreateCanvas(crowdedModel, viewBox);

                    try
                    {
                        visibleModel.Document.Selection.Set(visibleHandles.ToArray());
                        visibleModel.Execute("MOVE");
                        visibleModel.Execute("0,0");
                        visibleCanvas.MoveCursorTo(25, 15);
                        byte[] expectedPixels = RenderPixels(visibleCanvas);
                        int visiblePaths = visibleCanvas.LastGhostPathsDrawn;

                        crowdedModel.Document.Selection.Set(crowdedHandles.ToArray());
                        crowdedModel.Execute("MOVE");
                        crowdedModel.Execute("0,0");
                        crowdedCanvas.MoveCursorTo(25, 15);
                        byte[] actualPixels = RenderPixels(crowdedCanvas);
                        int crowdedPaths = crowdedCanvas.LastGhostPathsDrawn;

                        Assert.True(visiblePaths > 10, "visiblePaths: " + visiblePaths);
                        Assert.InRange(crowdedPaths, visiblePaths, 200);
                        Assert.Equal(expectedPixels, actualPixels);
                    }
                    finally
                    {
                        visibleCanvas.Dispose();
                        crowdedCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void AGhostDraggedCompletelyOffScreen_DrawsNoGhostFigures_KeepsRubberBand_AndDrawsAgainWhenBackInView()
        {
            OnSta(() =>
            {
                var viewBox = new DisplayBox(0, 0, 400, 300);
                using (var folder = new TestFolder())
                {
                    var db = new DxfDatabase("AC1027");
                    var handles = new List<string>(500);

                    for (int i = 0; i < 500; i++)
                    {
                        double x = 20.0 + (i % 25) * 12.0;
                        double y = 20.0 + (i / 25) * 12.0;
                        var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 8.0, 0));
                        db.ModelSpace.AppendEntity(line);
                        handles.Add(line.Handle);
                    }

                    var model = new MainViewModel();
                    Assert.True(model.Open(folder.Write("offscreen-all.dxf", db)));
                    CadCanvas canvas = CreateCanvas(model, viewBox);

                    try
                    {
                        byte[] idlePixels = RenderPixels(canvas);

                        model.Document.Selection.Set(handles.ToArray());
                        model.Execute("MOVE");
                        model.Execute("50,150");

                        // Shift 50 000 units right: all 500 ghost lines leave the view, while the rubber band from (50, 150) crosses it.
                        canvas.MoveCursorTo(50050, 150);
                        byte[] offScreenPixels = RenderPixels(canvas);

                        Assert.Equal(0, canvas.LastGhostFiguresDrawn);
                        Assert.Equal(0, canvas.LastGhostPathsDrawn);
                        Assert.NotEqual(idlePixels, offScreenPixels);

                        // Move back inside the view: chunks lazily build and draw.
                        canvas.MoveCursorTo(60, 155);
                        byte[] backInViewPixels = RenderPixels(canvas);

                        Assert.True(canvas.LastGhostFiguresDrawn > 0);
                        Assert.Equal(500, canvas.LastGhostPathsDrawn);
                        Assert.NotEqual(offScreenPixels, backInViewPixels);
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void RotateScaleAndMirrorDrags_CullAndDrawUsingTransformedBoxCorners_AndPixelsMatch()
        {
            OnSta(() =>
            {
                var viewBox = new DisplayBox(0, 0, 400, 300);
                using (var folder = new TestFolder())
                {
                    // ROTATE: 5 green lines at (-200..-100, 120..220) rotate -90 deg about (0,0) into (120..220, 100..200) inside the view;
                    // 500 red lines at (1000..2000, 0..500) rotate -90 deg to (0..500, -2000..-1000), staying off screen.
                    byte[] rotateExpected = RunTransformCase(
                        folder,
                        "rot-vis.dxf",
                        viewBox,
                        false,
                        "ROTATE",
                        "0,0",
                        new GeoPoint2(0, -100),
                        out int rotVisPaths
                    );
                    byte[] rotateActual = RunTransformCase(
                        folder,
                        "rot-all.dxf",
                        viewBox,
                        true,
                        "ROTATE",
                        "0,0",
                        new GeoPoint2(0, -100),
                        out int rotAllPaths
                    );
                    Assert.Equal(5, rotVisPaths);
                    Assert.InRange(rotAllPaths, 5, 64);
                    Assert.Equal(rotateExpected, rotateActual);

                    // SCALE: 5 lines at (1000..1200, 1000..1200) scaled by 0.2 about (0,0) land at (200..240, 200..240) inside the view;
                    // 500 lines at (50000..60000, 0..500) scale to (10000..12000, 0..100), staying off screen.
                    byte[] scaleExpected = RunTransformCase(
                        folder,
                        "scl-vis.dxf",
                        viewBox,
                        false,
                        "SCALE",
                        "0,0",
                        new GeoPoint2(0.2, 0),
                        out int sclVisPaths
                    );
                    byte[] scaleActual = RunTransformCase(
                        folder,
                        "scl-all.dxf",
                        viewBox,
                        true,
                        "SCALE",
                        "0,0",
                        new GeoPoint2(0.2, 0),
                        out int sclAllPaths
                    );
                    Assert.Equal(5, sclVisPaths);
                    Assert.InRange(sclAllPaths, 5, 64);
                    Assert.Equal(scaleExpected, scaleActual);

                    // MIRROR: 5 lines at (-250..-150, 80..180) mirrored across the Y axis land at (150..250, 80..180) inside the view;
                    // 500 lines at (-50000..-40000, 0..500) mirror to (40000..50000, 0..500), staying off screen.
                    byte[] mirrorExpected = RunTransformCase(
                        folder,
                        "mir-vis.dxf",
                        viewBox,
                        false,
                        "MIRROR",
                        "0,0",
                        new GeoPoint2(0, 100),
                        out int mirVisPaths
                    );
                    byte[] mirrorActual = RunTransformCase(
                        folder,
                        "mir-all.dxf",
                        viewBox,
                        true,
                        "MIRROR",
                        "0,0",
                        new GeoPoint2(0, 100),
                        out int mirAllPaths
                    );
                    Assert.Equal(5, mirVisPaths);
                    Assert.InRange(mirAllPaths, 5, 64);
                    Assert.Equal(mirrorExpected, mirrorActual);
                }
            });
        }

        private static byte[] RunTransformCase(
            TestFolder folder,
            string fileName,
            DisplayBox viewBox,
            bool includeOffScreen,
            string command,
            string basePoint,
            GeoPoint2 cursor,
            out int pathsDrawn
        )
        {
            var db = new DxfDatabase("AC1027");
            var handles = new List<string>();

            for (int i = 0; i < 5; i++)
            {
                DxfLine line;

                if (command == "ROTATE")
                {
                    line = new DxfLine(
                        new GeoPoint3(-200.0 + 10.0 * i, 120.0 + 20.0 * i, 0),
                        new GeoPoint3(-100.0, 120.0 + 20.0 * i, 0)
                    )
                    {
                        ColorIndex = 3,
                    };
                }
                else if (command == "SCALE")
                {
                    line = new DxfLine(
                        new GeoPoint3(1000.0, 1000.0 + 40.0 * i, 0),
                        new GeoPoint3(1200.0, 1000.0 + 40.0 * i, 0)
                    )
                    {
                        ColorIndex = 3,
                    };
                }
                else
                {
                    line = new DxfLine(
                        new GeoPoint3(-250.0, 80.0 + 20.0 * i, 0),
                        new GeoPoint3(-150.0, 80.0 + 20.0 * i, 0)
                    )
                    {
                        ColorIndex = 3,
                    };
                }

                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            if (includeOffScreen)
            {
                for (int i = 0; i < 500; i++)
                {
                    double x =
                        command == "ROTATE" ? 1000.0 + (i % 25) * 40.0
                        : command == "SCALE" ? 50000.0 + (i % 25) * 400.0
                        : -50000.0 + (i % 25) * 400.0;
                    double y = (i / 25) * 25.0;
                    var far = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 30.0, y + 15.0, 0))
                    {
                        ColorIndex = 3,
                    };
                    db.ModelSpace.AppendEntity(far);
                    handles.Add(far.Handle);
                }
            }

            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write(fileName, db)));
            CadCanvas canvas = CreateCanvas(model, viewBox);

            try
            {
                model.Document.Selection.Set(handles.ToArray());
                model.Execute(command);
                model.Execute(basePoint);
                canvas.MoveCursorTo(cursor.X, cursor.Y);
                byte[] pixels = RenderPixels(canvas);
                pathsDrawn = canvas.LastGhostPathsDrawn;
                return pixels;
            }
            finally
            {
                canvas.Dispose();
            }
        }

        [Fact]
        public void CopyDrag_CullsOffScreenFiguresOfTheSameColour()
        {
            OnSta(() =>
            {
                var viewBox = new DisplayBox(0, 0, 400, 300);
                using (var folder = new TestFolder())
                {
                    var db = new DxfDatabase("AC1027");
                    var handles = new List<string>(505);

                    for (int i = 0; i < 5; i++)
                    {
                        var line = new DxfLine(
                            new GeoPoint3(40.0, 40.0 + 30.0 * i, 0),
                            new GeoPoint3(200.0, 40.0 + 30.0 * i, 0)
                        );
                        db.ModelSpace.AppendEntity(line);
                        handles.Add(line.Handle);
                    }

                    for (int i = 0; i < 500; i++)
                    {
                        double x = 20000.0 + (i % 25) * 50.0;
                        double y = (i / 25) * 50.0;
                        var far = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 30.0, y + 20.0, 0));
                        db.ModelSpace.AppendEntity(far);
                        handles.Add(far.Handle);
                    }

                    var model = new MainViewModel();
                    Assert.True(model.Open(folder.Write("copy.dxf", db)));
                    CadCanvas canvas = CreateCanvas(model, viewBox);

                    try
                    {
                        model.Document.Selection.Set(handles.ToArray());
                        model.Execute("COPY");
                        model.Execute("0,0");
                        canvas.MoveCursorTo(20, 10);
                        RenderPixels(canvas);

                        Assert.InRange(canvas.LastGhostPathsDrawn, 5, 64);
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void InsertBlockDrag_CullsOffScreenFiguresOfTheBlock()
        {
            OnSta(() =>
            {
                var viewBox = new DisplayBox(0, 0, 400, 300);
                using (var folder = new TestFolder())
                {
                    var db = new DxfDatabase("AC1027");
                    var block = new DxfBlockTableRecord { Name = "SPREAD" };
                    db.BlockTable.Add(block);

                    for (int i = 0; i < 5; i++)
                    {
                        block.AppendEntity(
                            new DxfLine(
                                new GeoPoint3(10.0, 10.0 + 20.0 * i, 0),
                                new GeoPoint3(120.0, 10.0 + 20.0 * i, 0)
                            )
                        );
                    }

                    for (int i = 0; i < 500; i++)
                    {
                        double x = 20000.0 + (i % 25) * 50.0;
                        double y = (i / 25) * 50.0;
                        block.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 30.0, y + 20.0, 0)));
                    }

                    var model = new MainViewModel();
                    Assert.True(model.Open(folder.Write("insert-drag.dxf", db)));
                    CadCanvas canvas = CreateCanvas(model, viewBox);

                    try
                    {
                        model.Execute("-INSERT");
                        model.Execute("SPREAD");
                        canvas.MoveCursorTo(50, 50);
                        RenderPixels(canvas);

                        Assert.InRange(canvas.LastGhostPathsDrawn, 5, 64);
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void PanDuringDrag_DrawsGroupThatEntersThePannedView_WhileCullingOffScreenGroups()
        {
            OnSta(() =>
            {
                var viewBox = new DisplayBox(0, 0, 400, 300);
                using (var folder = new TestFolder())
                {
                    var db = new DxfDatabase("AC1027");
                    var handles = new List<string>(1080);

                    // Group A: 40 lines inside the initial view (0..400, 0..300).
                    for (int i = 0; i < 40; i++)
                    {
                        double y = 30.0 + i * 5.0;
                        var line = new DxfLine(new GeoPoint3(40.0, y, 0), new GeoPoint3(300.0, y, 0));
                        db.ModelSpace.AppendEntity(line);
                        handles.Add(line.Handle);
                    }

                    // Group B: 40 lines off the initial view at x = 4040..4300, entering the view after panning +4000 in X.
                    for (int i = 0; i < 40; i++)
                    {
                        double y = 30.0 + i * 5.0;
                        var line = new DxfLine(new GeoPoint3(4040.0, y, 0), new GeoPoint3(4300.0, y, 0));
                        db.ModelSpace.AppendEntity(line);
                        handles.Add(line.Handle);
                    }

                    // Group C: 1 000 lines far off screen even after panning.
                    for (int i = 0; i < 1000; i++)
                    {
                        double x = 50000.0 + (i % 50) * 60.0;
                        double y = (i / 50) * 60.0;
                        var far = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 40.0, y + 20.0, 0));
                        db.ModelSpace.AppendEntity(far);
                        handles.Add(far.Handle);
                    }

                    var model = new MainViewModel();
                    Assert.True(model.Open(folder.Write("pan-drag.dxf", db)));
                    CadCanvas canvas = CreateCanvas(model, viewBox);

                    try
                    {
                        model.Document.Selection.Set(handles.ToArray());
                        model.Execute("MOVE");
                        model.Execute("0,0");

                        // Initial view: Group A is in view, Groups B and C are culled.
                        canvas.MoveCursorTo(15, 10);
                        RenderPixels(canvas);
                        int drawnBeforePan = canvas.LastGhostPathsDrawn;
                        Assert.InRange(drawnBeforePan, 40, 128);

                        // Pan the view +4000 drawing units right between two cursor moves while the drag stays active:
                        // Group B enters the view (lazily built and drawn), Group A leaves, and Group C stays culled.
                        canvas.View.Pan(-4000.0 * canvas.View.PixelsPerUnit, 0.0);
                        canvas.MoveCursorTo(20, 12);
                        byte[] firstPannedPixels = RenderPixels(canvas);
                        int drawnAfterPan = canvas.LastGhostPathsDrawn;
                        Assert.InRange(drawnAfterPan, 40, 128);

                        // A second cursor move shifts Group B inside the panned view, proving its pixels were drawn there.
                        canvas.MoveCursorTo(28, 18);
                        byte[] secondPannedPixels = RenderPixels(canvas);
                        Assert.InRange(canvas.LastGhostPathsDrawn, 40, 128);
                        Assert.NotEqual(firstPannedPixels, secondPannedPixels);
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void RotateByThirtyDegrees_DrawsPartlyVisibleGroupDecidedByBoxCorners_AndPixelsMatch()
        {
            OnSta(() =>
            {
                var viewBox = new DisplayBox(0, 0, 400, 300);
                using (var folder = new TestFolder())
                {
                    // Cursor at +30 degrees from (0, 0).
                    var angle30 = new GeoPoint2(100.0 * Math.Cos(Math.PI / 6.0), 100.0 * Math.Sin(Math.PI / 6.0));
                    byte[] expected = RunThirtyDegreeRotateCase(
                        folder,
                        "rot30-vis.dxf",
                        viewBox,
                        false,
                        angle30,
                        out int visAtZero,
                        out int visAt30
                    );
                    byte[] actual = RunThirtyDegreeRotateCase(
                        folder,
                        "rot30-all.dxf",
                        viewBox,
                        true,
                        angle30,
                        out int allAtZero,
                        out int allAt30
                    );

                    // Before rotation (0 degrees) every group lies below y = 0 (or far right), so nothing is drawn.
                    Assert.Equal(0, visAtZero);
                    Assert.Equal(0, allAtZero);

                    // At +30 degrees, the partly visible bar and corner-only group swing into view while 1 000 far lines stay culled.
                    Assert.Equal(20, visAt30);
                    Assert.InRange(allAt30, 20, 128);
                    Assert.Equal(expected, actual);
                }
            });
        }

        private static byte[] RunThirtyDegreeRotateCase(
            TestFolder folder,
            string fileName,
            DisplayBox viewBox,
            bool includeOffScreen,
            GeoPoint2 angle30,
            out int pathsAtZero,
            out int pathsAt30
        )
        {
            var db = new DxfDatabase("AC1027");
            var handles = new List<string>();

            // Bar at (260..460, -140..-104): completely below the view at 0 deg; at +30 deg corner (260, -140) lands inside
            // (295, 9) while corner (460, -104) stays outside the right edge at (450, 140).
            for (int i = 0; i < 10; i++)
            {
                double y = -140.0 + i * 4.0;
                var line = new DxfLine(new GeoPoint3(260.0, y, 0), new GeoPoint3(460.0, y, 0)) { ColorIndex = 3 };
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            // Box at (400..500, -140..-50): completely below the view at 0 deg; at +30 deg its centre (450, -95) rotates to
            // (437, 143) outside the right edge, while corner (400, -50) rotates to (371, 157) inside the view — only the
            // four-corner transform catches it.
            for (int i = 0; i < 10; i++)
            {
                double y = -140.0 + i * 10.0;
                var line = new DxfLine(new GeoPoint3(400.0, y, 0), new GeoPoint3(500.0, y, 0)) { ColorIndex = 5 };
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            if (includeOffScreen)
            {
                for (int i = 0; i < 1000; i++)
                {
                    double x = 20000.0 + (i % 50) * 60.0;
                    double y = -2000.0 + (i / 50) * 40.0;
                    var far = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 40.0, y + 20.0, 0))
                    {
                        ColorIndex = 3,
                    };
                    db.ModelSpace.AppendEntity(far);
                    handles.Add(far.Handle);
                }
            }

            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write(fileName, db)));
            CadCanvas canvas = CreateCanvas(model, viewBox);

            try
            {
                model.Document.Selection.Set(handles.ToArray());
                model.Execute("ROTATE");
                model.Execute("0,0");

                canvas.MoveCursorTo(100, 0);
                RenderPixels(canvas);
                pathsAtZero = canvas.LastGhostPathsDrawn;

                canvas.MoveCursorTo(angle30.X, angle30.Y);
                byte[] pixels = RenderPixels(canvas);
                pathsAt30 = canvas.LastGhostPathsDrawn;
                return pixels;
            }
            finally
            {
                canvas.Dispose();
            }
        }
    }
}
