using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using OpenCAD2D.Windows;
using OpenCAD2D.Wpf;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;
using Path = System.IO.Path;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A tool's grips driven by the canvas's own mouse events, in a window that is never shown.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ToolGripWindowTests : IDisposable
    {
        private sealed class End : GripData
        {
            public List<string> Calls { get; init; }

            public override string GetTooltip() => "Pipe end";

            public override ReturnValue OnHotGrip(ObjectId entityId, Context contextFlags)
            {
                Calls.Add("OnHotGrip");
                return ReturnValue.Ok;
            }

            public override ReturnValue OnHover(ObjectId entityId, Context contextFlags)
            {
                Calls.Add("OnHover");
                return ReturnValue.Ok;
            }

            public override IEnumerable<IMenuItem> OnRightClick(
                GripDataCollection hotGrips,
                ObjectIdCollection entities
            )
            {
                Calls.Add("OnRightClick " + hotGrips.Count + " " + entities.Count);
                var item = new MenuItem("Cap the end");
                item.Click += (_, _) => Calls.Add("Clicked");
                return new[] { item };
            }
        }

        private sealed class Ends : GripOverrule
        {
            public List<string> Calls { get; } = new();

            private readonly Dictionary<ObjectId, End> _grips = new();

            public override void GetGripPoints(
                Entity entity,
                GripDataCollection grips,
                double curViewUnitSize,
                int gripSize,
                Vector3d curViewDir,
                GetGripPointsFlags bitFlags
            )
            {
                if (!_grips.TryGetValue(entity.ObjectId, out End end))
                {
                    _grips[entity.ObjectId] = end = new End { Calls = Calls };
                }

                end.GripPoint = ((Line)entity).EndPoint;
                grips.Add(end);
            }

            public override void MoveGripPointsAt(
                Entity entity,
                GripDataCollection grips,
                Vector3d offset,
                MoveGripPointsFlags bitFlags
            )
            {
                Calls.Add("Move " + grips.Count);
                ((Line)entity).EndPoint += offset;
            }
        }

        private readonly Ends _grips = new();
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m24-" + Guid.NewGuid().ToString("N"));

        public ToolGripWindowTests() => Directory.CreateDirectory(_folder);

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
        public void TheMouseReachesAToolsGripsAsItsOwn()
        {
            MainViewModel model = null;
            CadWorkspace workspace = null;
            var said = new List<string>();
            Point at = default;
            ModifierKeys keys = ModifierKeys.None;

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

            void Raise(RoutedEvent routed, double x, double y, MouseButton button = MouseButton.Left)
            {
                CadCanvas canvas = workspace.DrawingCanvas;
                at = GripShapes.ToScreen(canvas.View, new GeoPoint2(x, y), canvas.PixelScale);
                canvas.Pointer = _ => at;
                canvas.KeysHeld = () => keys;
                MouseEventArgs args =
                    routed == UIElement.MouseMoveEvent
                        ? new MouseEventArgs(Mouse.PrimaryDevice, 0)
                        : new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button);
                args.RoutedEvent = routed;
                canvas.RaiseEvent(args);
            }

            void Click(double x, double y, MouseButton button = MouseButton.Left)
            {
                Raise(UIElement.MouseMoveEvent, x, y);
                Raise(UIElement.MouseDownEvent, x, y, button);
                Raise(UIElement.MouseUpEvent, x, y, button);
            }

            (double, double) EndOf(int line) =>
                model
                    .Document.Database.ModelSpace.OfType<DxfLine>()
                    .Skip(line)
                    .Select(l => (Math.Round(l.EndPoint.X, 3), Math.Round(l.EndPoint.Y, 3)))
                    .First();

            void Took(string step) => said.Add(step + ": " + string.Join(", ", _grips.Calls.Distinct()));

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
                    drawing.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(100, 140, 0), new GeoPoint3(200, 140, 0))
                    );
                    string path = Path.Combine(_folder, "a.dxf");
                    drawing.Save(path);
                    Assert.True(model.Open(path));
                    HostApplicationServices.ActiveDocument = () => model.Document;
                    HostApplicationServices.SessionOf = d => d == model.Document ? model.Session : null;
                    CadCodeHost.ActiveSession = () => model.Session;
                    workspace = new CadWorkspace { DataContext = model };
                    WindowHooks.Silence(model);
                    Overrule.AddOverrule(RXObject.GetClass(typeof(Line)), _grips, false);
                    Lay();
                    model.Session.View.ZoomTo(new DisplayBox(60, 40, 260, 200), 0.0);
                    model.Document.Selection.Add(model.Document.Database.ModelSpace.Select(e => e.Handle).ToArray());
                    Lay();

                    Raise(UIElement.MouseMoveEvent, 200, 100);
                    Took("hover");
                    _grips.Calls.Clear();

                    Click(200, 100);
                    Assert.True(model.Session.IsGripEditing, "a click starts the grip edit");
                    Took("click");
                    _grips.Calls.Clear();
                    CadMenuItemViewModel item = model
                        .CanvasMenu()
                        .FirstOrDefault(i => i.Header?.Contains("Cap the end") == true);
                    Assert.NotNull(item);
                    item.Command.Execute(null);
                    Took("menu");
                    _grips.Calls.Clear();
                    model.Session.Escape();
                    Lay();

                    // Both ends made hot with Shift, then dragged from one of them.
                    keys = ModifierKeys.Shift;
                    Click(200, 100);
                    Click(200, 140);
                    keys = ModifierKeys.None;
                    Click(200, 100);
                    _grips.Calls.Clear();
                    Click(210, 110);
                    Took("two hot");
                    Assert.Equal((210, 110), EndOf(0));
                    Assert.Equal((210, 150), EndOf(1));
                    model.Session.Feed("U");
                    Assert.Equal((200, 100), EndOf(0));
                    Assert.Equal((200, 140), EndOf(1));
                    _grips.Calls.Clear();
                    Lay();

                    // Pressed on the grip and let go outside the canvas.
                    model.Document.Selection.Add(model.Document.Database.ModelSpace.Select(e => e.Handle).ToArray());
                    Lay();
                    Raise(UIElement.MouseMoveEvent, 200, 100);
                    Raise(UIElement.MouseDownEvent, 200, 100);
                    Raise(UIElement.MouseMoveEvent, 1000, 1000);
                    Raise(UIElement.MouseUpEvent, 1000, 1000);
                    Took("outside");
                    Assert.False(model.Session.IsGripEditing);
                    Assert.Equal((1000, 1000), EndOf(0));
                    model.Session.Feed("U");
                    Assert.Equal((200, 100), EndOf(0));
                },
                () => workspace.DrawingCanvas.Dispose()
            );

            Assert.Equal(
                new[]
                {
                    "hover: OnHover",
                    "click: OnHotGrip",
                    "menu: OnRightClick 1 1, Clicked",
                    "two hot: Move 1",
                    "outside: OnHover, OnHotGrip, Move 1",
                },
                said
            );
        }
    }
}
