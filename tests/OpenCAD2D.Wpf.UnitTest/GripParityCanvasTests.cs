using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Audit60 rows H1, H2 and H8 in WPF: GRIP* colour/tip/mode variables honoured on canvas and persisted across
    /// sessions, GRIPOBJLIMIT suppressing all grips when exceeded and showing all at 0, and locked-layer objects
    /// showing no grips on canvas or model tiles.
    /// </summary>
    public sealed class GripParityCanvasTests : IDisposable
    {
        private const int Width = 600;
        private const int Height = 400;

        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static int[] Pixels(CadCanvas canvas)
        {
            canvas.RenderNow();
            canvas.UpdateLayout();
            var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(canvas);
            var pixels = new int[Width * Height];
            bitmap.CopyPixels(pixels, Width * 4, 0);
            return pixels;
        }

        private static int Pixel(int[] pixels, Point at, double dx = 0.0, double dy = 0.0) =>
            pixels[(int)Math.Round(at.Y + dy) * Width + (int)Math.Round(at.X + dx)] & 0xFFFFFF;

        private static bool HasColourNear(int[] pixels, Point at, int radius, int rgb)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int x = (int)Math.Round(at.X) + dx;
                    int y = (int)Math.Round(at.Y) + dy;

                    if (x >= 0 && y >= 0 && x < Width && y < Height && (pixels[y * Width + x] & 0xFFFFFF) == rgb)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        [Fact]
        public void H2_GripObjLimit_HidesAllGripsOverLimit_AndShowsAllWhenZero()
        {
            var database = new DxfDatabase("AC1027");
            var handles = new List<string>();

            for (int i = 0; i < 105; i++)
            {
                var line = new DxfLine(new GeoPoint3(i * 2, 0, 0), new GeoPoint3(i * 2, 10, 0));
                database.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            CadDocument document = CadDocument.From(database, "limit.dxf");
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.OpenDocument(document);

            // Default GRIPOBJLIMIT = 100: 105 selected objects -> 0 grips (AutoCAD 2021 parity).
            Assert.Empty(CadCanvas.ShownGrips(document, handles, 0.0));

            // At exactly 100 selected objects -> grips are shown (300 grips for 100 lines).
            Assert.Equal(300, CadCanvas.ShownGrips(document, handles.Take(100).ToList(), 0.0).Count);

            // GRIPOBJLIMIT = 1: 2 objects -> 0 grips; 1 object -> 3 grips.
            model.Execute("GRIPOBJLIMIT");
            model.Execute("1");
            Assert.Empty(CadCanvas.ShownGrips(document, handles.Take(2).ToList(), 0.0));
            Assert.Equal(3, CadCanvas.ShownGrips(document, handles.Take(1).ToList(), 0.0).Count);

            // GRIPOBJLIMIT = 0: always show grips for every selected object (105 * 3 = 315 grips).
            model.Execute("GRIPOBJLIMIT");
            model.Execute("0");
            Assert.Equal(315, CadCanvas.ShownGrips(document, handles, 0.0).Count);
        }

        [Fact]
        public void H8_ShownGrips_ExcludesLockedLayerObjects_WhileKeepingUnlockedOnes()
        {
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "L1", IsLocked = true });
            var locked = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "L1" };
            var unlocked = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0)) { Layer = "0" };
            database.ModelSpace.AppendEntity(locked);
            database.ModelSpace.AppendEntity(unlocked);

            CadDocument document = CadDocument.From(database, "locked-canvas.dxf");

            Assert.Empty(CadCanvas.ShownGrips(document, new[] { locked.Handle }, 0.0));

            List<KeyValuePair<string, CadGrip>> mixed = CadCanvas.ShownGrips(
                document,
                new[] { locked.Handle, unlocked.Handle },
                0.0
            );
            Assert.Equal(3, mixed.Count);
            Assert.All(mixed, pair => Assert.Equal(unlocked.Handle, pair.Key));
        }

        [Fact]
        public void H1_GripColorHotHoverContourAndTips_AreHonouredOnCanvas_AndPersistAcrossSessions()
        {
            string settingsFile = Path.Combine(_folder.FullPath, "grip-settings.json");

            PythonWindowKit.OnWindowThread(() =>
            {
                DxfDatabase database = CadTemplate.CreateMetric();
                var panel = new DxfBlockTableRecord { Name = "OC_TIP_PANEL", Origin = new GeoPoint3(0, 0, 0) };
                database.BlockTable.Add(panel);
                DxfLine[] sides =
                {
                    new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)),
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)),
                    new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)),
                };

                foreach (DxfLine side in sides)
                {
                    panel.AppendEntity(side);
                }

                DxfBlockLinearParameter width = panel.AddLinearParameter(
                    "Width",
                    null,
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(100, 0, 0),
                    -20,
                    DxfBlockParameterValueSet.List(new[] { 100.0, 150.0 })
                );
                panel.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 60), sides);
                var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), panel);
                database.ModelSpace.AppendEntity(insert);

                var line = new DxfLine(new GeoPoint3(0, 80, 0), new GeoPoint3(100, 80, 0));
                database.ModelSpace.AppendEntity(line);

                var model = new MainViewModel { SettingsPath = settingsFile };
                model.OpenDocument(CadDocument.From(database, "colours.dxf"));

                var canvas = new CadCanvas
                {
                    Document = model.Document,
                    Space = model.Space,
                    View = model.View,
                    Session = model.Session,
                    Snap = model.Snap,
                };

                try
                {
                    canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                    canvas.Measure(new Size(Width, Height));
                    canvas.Arrange(new Rect(0, 0, Width, Height));
                    canvas.RenderNow();
                    canvas.View.ZoomTo(new DisplayBox(-20, -20, 120, 100));
                    canvas.Options.SelectionColor = 0xD29922;
                    model.Document.Selection.Set(new[] { line.Handle });

                    // Set GRIPCOLOR=3 (green #00FF00), GRIPCONTOUR=7 (white #FFFFFF), GRIPHOVER=5 (blue #0000FF), GRIPHOT=2 (yellow #FFFF00).
                    model.Execute("GRIPCOLOR");
                    model.Execute("3");
                    model.Execute("GRIPCONTOUR");
                    model.Execute("7");
                    model.Execute("GRIPHOVER");
                    model.Execute("5");
                    model.Execute("GRIPHOT");
                    model.Execute("2");

                    Point endGrip = CanvasMouseTests.At(canvas, 0, 80);
                    int[] unselected = Pixels(canvas);
                    Assert.Equal(0x00FF00, Pixel(unselected, endGrip));
                    Assert.True(HasColourNear(unselected, endGrip, 9, 0xFFFFFF));

                    // Hover -> ACI 5 (#0000FF).
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, endGrip);
                    int[] hovered = Pixels(canvas);
                    Assert.Equal(0x0000FF, Pixel(hovered, endGrip));

                    // Click -> hot ACI 2 (#FFFF00).
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, endGrip);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, endGrip);
                    int[] hot = Pixels(canvas);
                    Assert.Equal(0xFFFF00, Pixel(hot, endGrip));

                    model.Escape();

                    // GRIPTIPS = 0 suppresses dynamic block grip tip on hover.
                    model.Document.Selection.Set(new[] { insert.Handle });
                    canvas.RenderNow();
                    CadGrip custom = CadGrips.Of(model.Document.FindEntity(insert.Handle)).First(g => g.Custom != null);
                    Point customPt = CanvasMouseTests.At(canvas, custom.Point.X, custom.Point.Y);
                    var tipField = typeof(CadCanvas).GetField(
                        "_gripTip",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                    );
                    Assert.NotNull(tipField);

                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, customPt);
                    Assert.NotNull(tipField.GetValue(canvas));

                    model.Execute("GRIPTIPS");
                    model.Execute("0");
                    canvas.RenderNow();
                    Assert.Null(tipField.GetValue(canvas));

                    // Persist and reload in a fresh MainViewModel session.
                    model.Execute("GRIPS");
                    model.Execute("1");
                    model.Execute("GRIPBLOCK");
                    model.Execute("1");
                    model.Execute("GRIPOBJLIMIT");
                    model.Execute("42");
                    model.Execute("CENTERMT");
                    model.Execute("1");
                    model.Settings.Save(settingsFile);

                    var reloaded = new MainViewModel { SettingsPath = settingsFile };
                    reloaded.ApplySettings(GlobalSettings.Load(settingsFile));
                    reloaded.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "reloaded.dxf"));

                    Assert.Equal(1, reloaded.Session.Registry.FindVariable("GRIPS").ValueForLisp(reloaded.Session));
                    Assert.Equal(1, reloaded.Session.Registry.FindVariable("GRIPBLOCK").ValueForLisp(reloaded.Session));
                    Assert.Equal(
                        42,
                        reloaded.Session.Registry.FindVariable("GRIPOBJLIMIT").ValueForLisp(reloaded.Session)
                    );
                    Assert.Equal(3, reloaded.Session.Registry.FindVariable("GRIPCOLOR").ValueForLisp(reloaded.Session));
                    Assert.Equal(2, reloaded.Session.Registry.FindVariable("GRIPHOT").ValueForLisp(reloaded.Session));
                    Assert.Equal(5, reloaded.Session.Registry.FindVariable("GRIPHOVER").ValueForLisp(reloaded.Session));
                    Assert.Equal(
                        7,
                        reloaded.Session.Registry.FindVariable("GRIPCONTOUR").ValueForLisp(reloaded.Session)
                    );
                    Assert.Equal(0, reloaded.Session.Registry.FindVariable("GRIPTIPS").ValueForLisp(reloaded.Session));
                    Assert.Equal(1, reloaded.Session.Registry.FindVariable("CENTERMT").ValueForLisp(reloaded.Session));
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void H2_CadTilesView_HonoursGripObjLimit_AndH8_ExcludesLockedLayers()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var database = new DxfDatabase("AC1027");
                database.LayerTable.Add(new DxfLayerTableRecord { Name = "L1", IsLocked = true });
                var handles = new List<string>();

                for (int i = 0; i < 5; i++)
                {
                    var line = new DxfLine(new GeoPoint3(i * 10, 0, 0), new GeoPoint3(i * 10, 10, 0));
                    database.ModelSpace.AppendEntity(line);
                    handles.Add(line.Handle);
                }

                var locked = new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(110, 0, 0)) { Layer = "L1" };
                database.ModelSpace.AppendEntity(locked);

                CadDocument document = CadDocument.From(database, "tiles-limit.dxf");
                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "tiles-settings.json") };
                model.OpenDocument(document);
                document.Selection.Set(handles);

                var options = new CanvasOptions { Selected = document.Selection.Handles };
                var tilesView = new CadTilesView();
                tilesView.Attach(model, options);

                var gripsMethod = typeof(CadTilesView).GetMethod(
                    "Grips",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                );
                Assert.NotNull(gripsMethod);

                // Default GRIPOBJLIMIT=100: 5 lines -> 15 grips.
                var grips5 = (List<KeyValuePair<string, CadGrip>>)gripsMethod.Invoke(tilesView, new object[] { 0.0 });
                Assert.Equal(15, grips5.Count);

                // GRIPOBJLIMIT=3: 5 selected > 3 -> 0 grips.
                model.Execute("GRIPOBJLIMIT");
                model.Execute("3");
                var gripsOver =
                    (List<KeyValuePair<string, CadGrip>>)gripsMethod.Invoke(tilesView, new object[] { 0.0 });
                Assert.Empty(gripsOver);

                // GRIPOBJLIMIT=0: unlimited -> 15 grips restored.
                model.Execute("GRIPOBJLIMIT");
                model.Execute("0");
                var gripsZero =
                    (List<KeyValuePair<string, CadGrip>>)gripsMethod.Invoke(tilesView, new object[] { 0.0 });
                Assert.Equal(15, gripsZero.Count);

                // Locked-layer line selected alone -> 0 grips.
                document.Selection.Set(new[] { locked.Handle });
                var gripsLocked =
                    (List<KeyValuePair<string, CadGrip>>)gripsMethod.Invoke(tilesView, new object[] { 0.0 });
                Assert.Empty(gripsLocked);
            });
        }
    }
}
