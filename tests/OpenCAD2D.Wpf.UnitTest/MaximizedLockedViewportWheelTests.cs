using System;
using System.Linq;
using System.Threading;
using System.Windows;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.CanvasMouseTests;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The wheel in a viewport whose display is locked: it zooms the paper, but while VPMAX has the viewport maximized it zooms
    /// the view of the viewport in model space, as AutoCAD 2021 does. Offscreen on an STA thread; the room's viewport is 200 by
    /// 150 about (150, 100) on the sheet, showing the room at 1:20.
    /// </summary>
    public class MaximizedLockedViewportWheelTests
    {
        private const int Width = 800;
        private const int Height = 600;

        [Fact]
        public void TheWheelInALockedViewportVpmaxHasMaximized_ZoomsItsViewNotThePaper()
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        var model = new MainViewModel();
                        model.Open(
                            folder.Write("room.dxf", TestFiles.RoomWithViewport(folder, out _, out string viewport))
                        );
                        model.SelectSpace(model.Document.Spaces.Single(s => s.Name == "Layout1"));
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
                        canvas.RenderNow();
                        model.Toggles.Single(t => t.Name == "OSNAP").IsOn = false;

                        var frame = (DxfViewport)model.Document.FindEntity(viewport);
                        frame.Locked = true;
                        model.Execute("VPMAX");
                        Assert.True(model.Document.IsViewportMaximized);
                        canvas.RenderNow();
                        double paperZoom = canvas.View.PixelsPerUnit;
                        double viewHeight = frame.ViewHeight;

                        Mouse(canvas, UIElement.MouseWheelEvent, new Point(Width / 2, Height / 2), delta: 120);
                        canvas.RenderNow();

                        Assert.Equal(paperZoom, canvas.View.PixelsPerUnit);
                        Assert.Equal(viewHeight / 1.2, frame.ViewHeight, 6);
                        Assert.True(frame.Locked);

                        model.Execute("VPMIN");
                        Assert.False(model.Document.IsViewportMaximized);
                        Assert.Equal(3000, frame.ViewHeight, 6);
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
    }
}
