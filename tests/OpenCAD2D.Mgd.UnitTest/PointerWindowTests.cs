using System;
using System.IO;
using System.IO.Packaging;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using OpenCAD2D.Wpf;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;
using Path = System.IO.Path;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What the app's canvas shows of a tool's grip and of what follows the cursor, drawn offscreen: a red circle for the
    /// grip, a green one and words at the cursor. Nothing is shown.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class PointerWindowTests : IDisposable
    {
        private sealed class Round : GripData
        {
            public override bool WorldDraw(
                GraphicsInterface.WorldDraw worldDraw,
                ObjectId entityId,
                DrawType type,
                Point3d? imageGripPoint,
                double dGripSize
            )
            {
                worldDraw.SubEntityTraits.Color = 1;
                worldDraw.Geometry.Circle(GripPoint, 4 * dGripSize, Vector3d.ZAxis);
                return true;
            }

            public override string GetTooltip() => "End";
        }

        private sealed class Grips : GripOverrule
        {
            public override void GetGripPoints(
                Entity entity,
                GripDataCollection grips,
                double curViewUnitSize,
                int gripSize,
                Vector3d curViewDir,
                GetGripPointsFlags bitFlags
            ) => grips.Add(new Round { GripPoint = ((Line)entity).EndPoint });
        }

        private readonly Grips _grips = new();
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m24-" + Guid.NewGuid().ToString("N"));

        public PointerWindowTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), _grips);
            CadCodeHost.ActiveSession = null;
            HostApplicationServices.ActiveDocument = null;
            HostApplicationServices.SessionOf = null;
            HostApplicationServices.WorkingDatabase = null;
            Directory.Delete(_folder, true);
        }

        [Fact]
        public void TheCanvasDrawsAToolsGripAndWhatFollowsTheCursor()
        {
            MainViewModel model = null;
            CadWorkspace workspace = null;
            PointMonitorEventHandler follow = (_, e) =>
            {
                e.AppendToolTipText("Pipe DN100");
                e.Context.DrawContext.SubEntityTraits.Color = 3;
                e.Context.DrawContext.Geometry.Circle(e.Context.ComputedPoint, 8, Vector3d.ZAxis);
            };
            Editor editor = null;
            (int Red, int Green) plain = default,
                followed = default,
                gripped = default;
            string shots = Environment.GetEnvironmentVariable("M24_SHOTS");

            void Lay()
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    workspace.Measure(new Size(800, 600));
                    workspace.Arrange(new Rect(0, 0, 800, 600));
                    workspace.UpdateLayout();
                    workspace.DrawingCanvas.RenderNow();
                }
            }

            (int Red, int Green) Count(string name)
            {
                CadCanvas canvas = workspace.DrawingCanvas;
                var picture = new RenderTargetBitmap(
                    (int)canvas.ActualWidth,
                    (int)canvas.ActualHeight,
                    96,
                    96,
                    PixelFormats.Pbgra32
                );
                var visual = new DrawingVisual();

                using (DrawingContext dc = visual.RenderOpen())
                {
                    dc.DrawRectangle(new VisualBrush(canvas), null, new Rect(0, 0, picture.Width, picture.Height));
                }

                picture.Render(visual);
                var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
                picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);

                if (!string.IsNullOrEmpty(shots))
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(picture));
                    using FileStream file = File.Create(Path.Combine(shots, name + ".png"));
                    encoder.Save(file);
                }

                int red = 0;
                int green = 0;

                for (int i = 0; i < pixels.Length; i += 4)
                {
                    red += pixels[i + 2] > 180 && pixels[i + 1] < 80 && pixels[i] < 60 ? 1 : 0;
                    green += pixels[i + 1] > 100 && pixels[i + 2] < 60 && pixels[i] < 60 ? 1 : 0;
                }

                return (red, green);
            }

            WindowTests.InWindow(
                () =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    MgdHost.Register();
                    model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };
                    WindowHooks.Silence(model);
                    var drawing = new DxfDatabase("AC1032");
                    drawing.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(200, 100, 0))
                    );
                    string path = Path.Combine(_folder, "a.dxf");
                    drawing.Save(path);
                    Assert.True(model.Open(path));
                    HostApplicationServices.ActiveDocument = () => model.Document;
                    HostApplicationServices.SessionOf = d => d == model.Document ? model.Session : null;
                    CadCodeHost.ActiveSession = () => model.Session;
                    workspace = new CadWorkspace { DataContext = model };
                    WindowHooks.Silence(model);
                    Lay();
                    model.Session.View.ZoomTo(new DisplayBox(80, 60, 220, 160), 0.0);
                    Lay();
                    plain = Count("1-plain");
                    editor = new ApplicationServices.Document(model.Session).Editor;
                    editor.PointMonitor += follow;
                    workspace.DrawingCanvas.MoveCursorTo(130, 130);
                    Lay();
                    followed = Count("2-followed");

                    // Off the drawing, what the handler drew goes with the cursor.
                    var leave = new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0)
                    {
                        RoutedEvent = UIElement.MouseLeaveEvent,
                    };
                    workspace.DrawingCanvas.RaiseEvent(leave);
                    Lay();
                    Assert.Equal((0, 0), Count("2b-left"));
                    editor.PointMonitor -= follow;
                    Overrule.AddOverrule(RXObject.GetClass(typeof(Line)), _grips, false);
                    workspace.DrawingCanvas.MoveCursorTo(131, 131);
                    model.Document.Selection.Add(
                        new[] { System.Linq.Enumerable.First(model.Document.Database.ModelSpace).Handle }
                    );
                    Lay();
                    gripped = Count("3-gripped");
                },
                () => workspace.DrawingCanvas.Dispose()
            );

            Assert.Equal((0, 0), plain);
            Assert.True(followed.Green > 50, $"green at the cursor {followed.Green}");
            Assert.Equal(0, gripped.Green);
            Assert.True(gripped.Red > 50, $"red of the grip {gripped.Red}");
        }
    }
}
