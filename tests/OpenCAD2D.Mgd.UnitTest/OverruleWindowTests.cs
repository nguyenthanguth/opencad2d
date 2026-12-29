using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using OpenCAD2D.Wpf;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What the app's canvas shows of an overrule and of transients, drawn offscreen: a red pipe along a line, green markers
    /// over it. Nothing is shown.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class OverruleWindowTests : IDisposable
    {
        private sealed class Pipe : DrawableOverrule
        {
            public override bool WorldDraw(Drawable drawable, WorldDraw wd)
            {
                var line = (Line)drawable;
                wd.SubEntityTraits.Color = 1;

                for (int i = 0; i <= 10; i++)
                {
                    Point3d at = line.StartPoint + ((line.EndPoint - line.StartPoint) * (i / 10.0));
                    wd.Geometry.Circle(at, 6, Vector3d.ZAxis);
                }

                return base.WorldDraw(drawable, wd);
            }
        }

        private sealed class Reads : DrawableOverrule
        {
            public System.Collections.Generic.List<string> Layers { get; } = new();

            public override bool WorldDraw(Drawable drawable, WorldDraw wd)
            {
                var entity = (Entity)drawable;

                using (Transaction tr = entity.Database.TransactionManager.StartTransaction())
                {
                    Layers.Add(((LayerTableRecord)tr.GetObject(entity.LayerId, OpenMode.ForRead)).Name);
                    tr.Commit();
                }

                wd.SubEntityTraits.Color = 3;
                return base.WorldDraw(drawable, wd);
            }
        }

        private readonly Reads _reads = new();
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m23-" + Guid.NewGuid().ToString("N"));
        private readonly Pipe _pipe = new();

        public OverruleWindowTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), _pipe);
            Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), _reads);
            HostApplicationServices.ActiveDocument = null;
            HostApplicationServices.SessionOf = null;
            HostApplicationServices.WorkingDatabase = null;
            Directory.Delete(_folder, true);
        }

        [Fact]
        public void TheCanvasDrawsTheOverruleAndTheTransients_AndNoLongerOnceTheyAreTakenAway()
        {
            MainViewModel model = null;
            CadWorkspace workspace = null;
            var marker = new OpenCAD2D.DatabaseServices.Circle(new Point3d(150, 130, 0), Vector3d.ZAxis, 10);
            var none = new IntegerCollection();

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

            // How many pixels of the canvas are red, and how many green.
            byte[] Pixels()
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
                return pixels;
            }

            // How many pixels of the canvas are red, and how many green.
            (int Red, int Green) Count()
            {
                byte[] pixels = Pixels();
                int red = 0;
                int green = 0;

                for (int i = 0; i < pixels.Length; i += 4)
                {
                    red += pixels[i + 2] > 180 && pixels[i + 1] < 80 && pixels[i] < 60 ? 1 : 0;
                    green += pixels[i + 1] > 100 && pixels[i + 2] < 60 && pixels[i] < 60 ? 1 : 0;
                }

                return (red, green);
            }

            (int Red, int Green) plain = default,
                piped = default,
                marked = default,
                bare = default,
                waiting = default,
                after = default,
                vectored = default,
                regenerated = default;
            bool highlightChanged = false;
            bool highlightGone = false;

            WindowTests.InWindow(
                () =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    MgdHost.Register();
                    model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };
                    var drawing = new DxfDatabase("AC1032");
                    drawing.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(200, 100, 0))
                    );
                    string path = Path.Combine(_folder, "a.dxf");
                    drawing.Save(path);
                    Assert.True(model.Open(path));
                    HostApplicationServices.ActiveDocument = () => model.Document;
                    HostApplicationServices.SessionOf = d => d == model.Document ? model.Session : null;
                    workspace = new CadWorkspace { DataContext = model };
                    WindowHooks.Silence(model);
                    Lay();
                    model.Session.View.ZoomTo(new DisplayBox(80, 60, 220, 160), 0.0);
                    Lay();
                    plain = Count();
                    Overrule.AddOverrule(RXObject.GetClass(typeof(Line)), _pipe, false);
                    Lay();
                    piped = Count();
                    marker.ColorIndex = 3;
                    TransientManager.CurrentTransientManager.AddTransient(
                        marker,
                        TransientDrawingMode.DirectTopmost,
                        128,
                        none
                    );
                    Lay();
                    marked = Count();
                    TransientManager.CurrentTransientManager.EraseTransient(marker, none);
                    Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), _pipe);
                    Lay();
                    bare = Count();

                    // A vector and a highlight of the screen alone, and both gone at a REGEN.
                    var screen = new ApplicationServices.Document(model.Session).Editor;
                    screen.DrawVector(new Point3d(100, 140, 0), new Point3d(200, 140, 0), 3, false);
                    Lay();
                    vectored = Count();
                    screen.Regen();
                    Lay();
                    byte[] plainPixels = Pixels();
                    using (var tr = HostApplicationServices.WorkingDatabase.TransactionManager.StartTransaction())
                    {
                        var space = (BlockTableRecord)
                            tr.GetObject(HostApplicationServices.WorkingDatabase.CurrentSpaceId, OpenMode.ForRead);
                        var line = (Line)tr.GetObject(space.Cast<ObjectId>().Single(), OpenMode.ForRead);
                        line.Highlight();
                        Lay();
                        highlightChanged = !plainPixels.SequenceEqual(Pixels());
                        screen.Regen();
                        Lay();
                        highlightGone = plainPixels.SequenceEqual(Pixels());
                        tr.Commit();
                    }

                    regenerated = Count();
                    model.Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () =>
                            {
                                Overrule.AddOverrule(RXObject.GetClass(typeof(Line)), _reads, false);
                                var editor = new ApplicationServices.Document(model.Session).Editor;
                                editor.GetPoint("\nPoint: ");
                                // Here on whatever thread the command goes on.
                                marker.ColorIndex = 1;
                                TransientManager.CurrentTransientManager.AddTransient(
                                    marker,
                                    TransientDrawingMode.Main,
                                    0,
                                    none
                                );
                                editor.GetPoint("\nPoint: ");
                            })));
                    model.Execute("Q");
                },
                () =>
                {
                    Assert.True(model.Session.IsRunning);
                    Lay();
                    waiting = Count();
                    model.Execute("150,130");
                },
                () =>
                {
                    Lay();
                    after = Count();
                    model.Session.Escape();
                    TransientManager.CurrentTransientManager.EraseTransient(marker, none);
                },
                () => workspace.DrawingCanvas.Dispose()
            );

            Assert.Equal((0, 0), plain);
            Assert.True(piped.Red > 500, $"red {piped.Red}");
            Assert.Equal(0, piped.Green);
            Assert.True(marked.Green > 50, $"green {marked.Green}");
            Assert.Equal((0, 0), bare);
            Assert.True(vectored.Green > 50, $"green of the vector {vectored.Green}");
            Assert.Equal((0, 0), regenerated);
            Assert.True(highlightChanged, "the highlight drew nothing");
            Assert.True(highlightGone, "the highlight stayed after REGEN");
            Assert.True(_reads.Layers.Count > 0, string.Join(" | ", model.Session.History));
            Assert.All(_reads.Layers, l => Assert.Equal("0", l));
            Assert.True(
                after.Red > 30,
                $"red of the transient {after.Red}: " + string.Join(" | ", model.Session.History)
            );
            Assert.True(waiting.Green > 50, $"green while a command waits {waiting.Green}");
        }
    }
}
