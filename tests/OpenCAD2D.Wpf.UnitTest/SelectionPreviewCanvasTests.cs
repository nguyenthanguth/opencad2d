using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Selection preview while dragging a selection box and hovering objects, controlled by SELECTIONPREVIEW and
    /// Global settings.
    /// </summary>
    public sealed class SelectionPreviewCanvasTests : IDisposable
    {
        private const int Width = 800;
        private const int Height = 600;
        private readonly TestFolder _folder = new TestFolder();

        /// <inheritdoc/>
        public void Dispose() => _folder.Dispose();

        private static void OnSta(Action work)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    work();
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

        /// <summary>
        /// Builds an 800x600 1:1 pixel canvas with three lines relative to the screen box (10,10)-(300,300)
        /// (which maps to drawing X in [10, 300], Y in [300, 590]):
        /// one wholly inside, one crossing the right edge, and one wholly outside.
        /// </summary>
        private static CadCanvas MakeThreeLineCanvas(
            out MainViewModel model,
            out string insideHandle,
            out string crossingHandle,
            out string outsideHandle,
            string settingsPath
        )
        {
            var db = new DxfDatabase("AC1027");
            var inside = new DxfLine(new GeoPoint3(50, 500, 0), new GeoPoint3(200, 500, 0)) { ColorIndex = 1 };
            var crossing = new DxfLine(new GeoPoint3(250, 450, 0), new GeoPoint3(450, 450, 0)) { ColorIndex = 1 };
            var outside = new DxfLine(new GeoPoint3(500, 100, 0), new GeoPoint3(700, 100, 0)) { ColorIndex = 1 };
            db.ModelSpace.AppendEntity(inside);
            db.ModelSpace.AppendEntity(crossing);
            db.ModelSpace.AppendEntity(outside);
            insideHandle = inside.Handle;
            crossingHandle = crossing.Handle;
            outsideHandle = outside.Handle;

            model = new MainViewModel { SettingsPath = settingsPath };
            model.OpenDocument(CadDocument.From(db, "preview.dxf"), "preview.dxf");
            var view = new CadView(Width, Height);
            view.ZoomTo(new DisplayBox(0, 0, Width, Height), 0.0);

            var canvas = new CadCanvas
            {
                Document = model.Document,
                Space = model.Space,
                View = view,
                Session = model.Session,
                Snap = model.Snap,
                SelectByDragging = true,
            };
            canvas.Measure(new Size(Width, Height));
            canvas.Arrange(new Rect(0, 0, Width, Height));
            canvas.RenderNow();
            return canvas;
        }

        [Fact]
        public void WindowAndCrossingBoxDrag_WithoutRelease_PopulatesPreviewDeterministicallyAndHighlightsBitmap()
        {
            OnSta(() =>
            {
                string settingsPath = Path.Combine(_folder.FullPath, "settings.json");
                CadCanvas canvas = MakeThreeLineCanvas(
                    out _,
                    out string inside,
                    out string crossing,
                    out string outside,
                    settingsPath
                );

                try
                {
                    // Window (left to right): press at (10,10), move to (300,300) without release.
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    canvas.RenderNow();

                    Assert.Equal(new[] { inside }, canvas.Options.Preview);

                    // Pixel at (125, 100) on the bitmap shows hover tint (red halfway to #3D9BFF -> ~158, 77, 127).
                    using (var bitmap = SkiaSharp.SKBitmap.Decode(canvas.BitmapPng()))
                    {
                        SkiaSharp.SKColor c = bitmap.GetPixel(125, 100);
                        Assert.InRange(c.Red, 150, 166);
                        Assert.InRange(c.Green, 70, 86);
                        Assert.InRange(c.Blue, 120, 136);
                    }

                    // Cancel clears Preview.
                    canvas.CancelGesture();
                    canvas.RenderNow();
                    Assert.Empty(canvas.Options.Preview);

                    // Crossing (right to left): press at (300,300), move to (10,10) without release.
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(300, 300));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    canvas.RenderNow();

                    var expected = new[] { inside, crossing };
                    Array.Sort(expected, StringComparer.Ordinal);
                    Assert.Equal(expected, canvas.Options.Preview);
                    Assert.DoesNotContain(outside, canvas.Options.Preview);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void TwoClickBox_WithoutSecondClick_PopulatesPreviewOnRenderTick()
        {
            OnSta(() =>
            {
                string settingsPath = Path.Combine(_folder.FullPath, "settings.json");
                CadCanvas canvas = MakeThreeLineCanvas(
                    out _,
                    out string inside,
                    out string crossing,
                    out _,
                    settingsPath
                );

                try
                {
                    canvas.SelectByDragging = false;
                    // Click first corner at (300,300) and move to (10,10) for a crossing box.
                    CanvasMouseTests.Click(canvas, new Point(300, 300));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    canvas.RenderNow();

                    var expected = new[] { inside, crossing };
                    Array.Sort(expected, StringComparer.Ordinal);
                    Assert.Equal(expected, canvas.Options.Preview);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void SelectionPreviewBits_ControlCommandPromptAndSelectObjects_AndNeverPreviewAtPointPrompt()
        {
            OnSta(() =>
            {
                string settingsPath = Path.Combine(_folder.FullPath, "settings.json");
                CadCanvas canvas = MakeThreeLineCanvas(
                    out MainViewModel model,
                    out string inside,
                    out _,
                    out _,
                    settingsPath
                );

                try
                {
                    // SELECTIONPREVIEW 0: empty at Command prompt and inside MOVE Select objects.
                    canvas.SelectionPreview = 0;
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    canvas.RenderNow();
                    Assert.Empty(canvas.Options.Preview);
                    canvas.CancelGesture();

                    model.Execute("MOVE");
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    canvas.RenderNow();
                    Assert.Empty(canvas.Options.Preview);
                    canvas.CancelGesture();
                    model.Escape();

                    // SELECTIONPREVIEW 1 (AutoCAD 2021: no command active): filled at Command prompt, empty in MOVE.
                    canvas.SelectionPreview = 1;
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    canvas.RenderNow();
                    Assert.Equal(new[] { inside }, canvas.Options.Preview);
                    canvas.CancelGesture();

                    model.Execute("MOVE");
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    canvas.RenderNow();
                    Assert.Empty(canvas.Options.Preview);
                    canvas.CancelGesture();
                    model.Escape();

                    // SELECTIONPREVIEW 2 (AutoCAD 2021: command asks for objects): empty at Command prompt, filled in MOVE.
                    canvas.SelectionPreview = 2;
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    canvas.RenderNow();
                    Assert.Empty(canvas.Options.Preview);
                    canvas.CancelGesture();

                    model.Execute("MOVE");
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    canvas.RenderNow();
                    Assert.Equal(new[] { inside }, canvas.Options.Preview);
                    canvas.CancelGesture();
                    model.Escape();

                    // At LINE's point prompt: empty even with SELECTIONPREVIEW 3 (hover and box).
                    canvas.SelectionPreview = 3;
                    model.Execute("LINE");
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(125, 100));
                    canvas.RenderNow();
                    Assert.Empty(canvas.Options.Preview);
                    Assert.Null(canvas.Options.Hover);
                    model.Escape();

                    // Single-object hover adds itself to Preview when enabled, and clears when SELECTIONPREVIEW disables it.
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(125, 100));
                    canvas.RenderNow();
                    Assert.Equal(inside, canvas.Options.Hover);
                    Assert.Equal(new[] { inside }, canvas.Options.Preview);

                    canvas.SelectionPreview = 2;
                    Assert.Null(canvas.Options.Hover);
                    Assert.Empty(canvas.Options.Preview);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void LockedLayerAndPromptFilteredObjects_AreExcludedFromPreview()
        {
            OnSta(() =>
            {
                var db = new DxfDatabase("AC1027");
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
                var unlockedLine = new DxfLine(new GeoPoint3(50, 500, 0), new GeoPoint3(200, 500, 0));
                var lockedLine = new DxfLine(new GeoPoint3(50, 450, 0), new GeoPoint3(200, 450, 0))
                {
                    Layer = "LOCKED",
                };
                var text = new DxfDBText
                {
                    Position = new GeoPoint3(80, 400, 0),
                    Height = 20,
                    TextString = "HELLO",
                };
                db.ModelSpace.AppendEntity(unlockedLine);
                db.ModelSpace.AppendEntity(lockedLine);
                db.ModelSpace.AppendEntity(text);

                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
                model.OpenDocument(CadDocument.From(db, "locked-filter.dxf"), "locked-filter.dxf");
                var view = new CadView(Width, Height);
                view.ZoomTo(new DisplayBox(0, 0, Width, Height), 0.0);

                var canvas = new CadCanvas
                {
                    Document = model.Document,
                    Space = model.Space,
                    View = view,
                    Session = model.Session,
                    Snap = model.Snap,
                    SelectByDragging = true,
                };

                try
                {
                    canvas.Measure(new Size(Width, Height));
                    canvas.Arrange(new Rect(0, 0, Width, Height));
                    canvas.RenderNow();

                    // Hovering the locked line puts nothing in Preview.
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(125, 150));
                    canvas.RenderNow();
                    Assert.Empty(canvas.Options.Preview);

                    // Crossing box over all three at Command prompt: locked line is excluded, unlocked line and text included.
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(300, 300));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    canvas.RenderNow();

                    Assert.Contains(unlockedLine.Handle, canvas.Options.Preview);
                    Assert.Contains(text.Handle, canvas.Options.Preview);
                    Assert.DoesNotContain(lockedLine.Handle, canvas.Options.Preview);
                    canvas.CancelGesture();

                    // JUSTIFYTEXT filters to texts/MTexts only: crossing box includes text, excludes both lines.
                    model.Execute("JUSTIFYTEXT");
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(300, 300));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    canvas.RenderNow();

                    Assert.Equal(new[] { text.Handle }, canvas.Options.Preview);
                    canvas.CancelGesture();
                    model.Escape();
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void BoxPreview_CapsAtTwoThousandHandles_FirstByOrdinalOrder()
        {
            OnSta(() =>
            {
                var db = new DxfDatabase("AC1027");
                var handles = new List<string>(2500);

                for (int i = 0; i < 2500; i++)
                {
                    double x = 20 + (i % 50) * 5.0;
                    double y = 320 + (i / 50) * 5.0;
                    var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 3.0, y, 0));
                    db.ModelSpace.AppendEntity(line);
                    handles.Add(line.Handle);
                }

                handles.Sort(StringComparer.Ordinal);
                var expected = handles.Take(CadCanvas.PreviewLimit).ToList();

                CadDocument doc = CadDocument.From(db, "cap-2500.dxf");
                var view = new CadView(Width, Height);
                view.ZoomTo(new DisplayBox(0, 0, Width, Height), 0.0);
                var canvas = new CadCanvas
                {
                    Document = doc,
                    Space = doc.ModelSpace,
                    View = view,
                    SelectByDragging = true,
                };

                try
                {
                    canvas.Measure(new Size(Width, Height));
                    canvas.Arrange(new Rect(0, 0, Width, Height));
                    canvas.RenderNow();

                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(5, 5));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(5, 5));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(350, 350));
                    canvas.RenderNow();

                    Assert.Equal(CadCanvas.PreviewLimit, canvas.Options.Preview.Count);
                    Assert.Equal(expected, canvas.Options.Preview);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void WindowDragInCommand_WithPickStyleOne_PreviewsWholeGroup()
        {
            OnSta(() =>
            {
                var db = new DxfDatabase("AC1027");
                var inside = new DxfLine(new GeoPoint3(50, 500, 0), new GeoPoint3(200, 500, 0)) { ColorIndex = 1 };
                var outside = new DxfLine(new GeoPoint3(500, 100, 0), new GeoPoint3(700, 100, 0)) { ColorIndex = 1 };
                db.ModelSpace.AppendEntity(inside);
                db.ModelSpace.AppendEntity(outside);
                db.NamedObjectsDictionary.SetAt("ACAD_GROUP", new DxfDBDictionary());
                var group = new DxfGroup("Pair", true);
                db.GroupDictionary.SetAt("PAIR", group);
                group.Append(new DxfEntity[] { inside, outside });

                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
                model.OpenDocument(CadDocument.From(db, "group-preview.dxf"), "group-preview.dxf");
                Assert.Equal(1, model.Document.PickStyle);

                var view = new CadView(Width, Height);
                view.ZoomTo(new DisplayBox(0, 0, Width, Height), 0.0);
                var canvas = new CadCanvas
                {
                    Document = model.Document,
                    Space = model.Space,
                    View = view,
                    Session = model.Session,
                    Snap = model.Snap,
                    SelectByDragging = true,
                };

                try
                {
                    canvas.Measure(new Size(Width, Height));
                    canvas.Arrange(new Rect(0, 0, Width, Height));
                    canvas.RenderNow();

                    model.Execute("MOVE");
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(10, 10));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    canvas.RenderNow();

                    var expected = new[] { inside.Handle, outside.Handle };
                    Array.Sort(expected, StringComparer.Ordinal);
                    Assert.Equal(expected, canvas.Options.Preview);

                    CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, new Point(300, 300));
                    canvas.RenderNow();
                    Assert.Empty(canvas.Options.Preview);
                    Assert.Equal(expected, model.Session.Gathering.OrderBy(h => h, StringComparer.Ordinal).ToArray());
                    model.Escape();
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void LassoRelease_ClearsPreview()
        {
            OnSta(() =>
            {
                string settingsPath = Path.Combine(_folder.FullPath, "settings.json");
                CadCanvas canvas = MakeThreeLineCanvas(out _, out string inside, out _, out _, settingsPath);

                try
                {
                    canvas.SelectByDragging = false;
                    // Clockwise in drawing coordinates (Y up): screen (30,60) -> (230,60) -> (230,140) -> (30,140).
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(30, 60));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(30, 60));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(230, 60));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(230, 140));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(30, 140));
                    canvas.RenderNow();

                    Assert.Equal(new[] { inside }, canvas.Options.Preview);

                    CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, new Point(30, 140));
                    canvas.RenderNow();

                    Assert.Empty(canvas.Options.Preview);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void SelectionPreviewVariable_AndGlobalSettingsTicks_RoundTripAndWireToCanvas()
        {
            string settingsPath = Path.Combine(_folder.FullPath, "settings.json");
            var model = new MainViewModel { SettingsPath = settingsPath };
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "vars.dxf"), "vars.dxf");

            // Default is 3; matches AutoCAD 2021 prompt wording and 0..3 range error.
            Assert.Equal(3, model.Settings.SelectionPreview);
            Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of("SELECTIONPREVIEW")));

            int changed = 0;
            model.SettingsChanged += (s, e) => changed++;

            model.Execute("SELECTIONPREVIEW");
            Assert.Equal("Enter new value for SELECTIONPREVIEW <3>:", model.Prompt);
            model.Execute("-1");
            Assert.Contains("Requires an integer between 0 and 3.", model.History);
            model.Execute("4");
            Assert.Contains("Requires an integer between 0 and 3.", model.History);
            model.Execute("1");
            Assert.Equal(1, model.Settings.SelectionPreview);
            Assert.Equal(1, changed);

            // Global settings > Canvas and cursor > Selection has the two ticks wired to bits 2 and 1.
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Canvas and cursor");
            GlobalSettingRow whenActive = dialog.Row(
                "Canvas and cursor",
                "Selection preview: when a command is active"
            );
            GlobalSettingRow whenIdle = dialog.Row("Canvas and cursor", "Selection preview: when no command is active");
            Assert.NotNull(whenActive);
            Assert.NotNull(whenIdle);
            Assert.False(whenActive.IsOn);
            Assert.True(whenIdle.IsOn);

            whenActive.IsOn = true;
            whenIdle.IsOn = false;
            Assert.True(dialog.Ok());
            Assert.Equal(2, model.Settings.SelectionPreview);
            Assert.Equal(2, GlobalSettings.Load(settingsPath).SelectionPreview);

            // CadWorkspace propagates Settings.SelectionPreview to DrawingCanvas.SelectionPreview.
            int wired = -1;
            OnSta(() =>
            {
                var workspace = new CadWorkspace { DataContext = model };
                workspace.Measure(new Size(Width, Height));
                workspace.Arrange(new Rect(0, 0, Width, Height));
                model.ApplySettings(new GlobalSettings { SelectionPreview = 1 });
                wired = workspace.DrawingCanvas.SelectionPreview;
                workspace.DrawingCanvas.Dispose();
            });
            Assert.Equal(1, wired);
        }
    }
}
