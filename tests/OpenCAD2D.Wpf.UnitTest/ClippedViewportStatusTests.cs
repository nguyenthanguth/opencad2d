using System;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A clipped viewport selected on the paper is selected with its clip boundary ("2 found"), as AutoCAD 2021 takes the two
    /// for one object: the status bar shows the viewport's scale and padlock, offscreen on an STA thread, no window shown.
    /// </summary>
    public class ClippedViewportStatusTests
    {
        [Fact]
        public void AClippedViewportSelectedWithItsBoundary_ShowsItsScaleAndPadlockOnTheStatusBar()
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        DxfDatabase db = TestFiles.RoomWithViewport(folder, out _, out string handle);
                        DxfViewport frame = db
                            .Layouts.Single(l => l.LayoutName == "Layout1")
                            .GetViewports()
                            .Single(v => v.Handle == handle);
                        var shape = new DxfPolyline();
                        shape.AddVertexAt(0, new GeoPoint2(60, 40), 0.0, 0.0, 0.0);
                        shape.AddVertexAt(1, new GeoPoint2(240, 40), 0.0, 0.0, 0.0);
                        shape.AddVertexAt(2, new GeoPoint2(150, 160), 0.0, 0.0, 0.0);
                        shape.Closed = true;
                        ((DxfBlockTableRecord)frame.Owner).AppendEntity(shape);
                        frame.ClipTo(shape);
                        string boundary = shape.Handle;

                        var model = new MainViewModel();
                        model.Open(folder.Write("room.dxf", db));
                        model.SelectSpace(model.Document.Spaces.Single(s => s.Name == "Layout1"));

                        // Selecting the clipped viewport takes its boundary too: two handles.
                        model.Document.Selection.Set(CadViewportClips.WithPartners(model.Document, new[] { handle }));
                        Assert.Equal(2, model.Document.Selection.Handles.Count);
                        Assert.Contains(boundary, model.Document.Selection.Handles);

                        Assert.True(model.HasViewportScale);
                        Assert.Equal("1:20", model.StatusScale);
                        Assert.False(model.IsViewportLocked);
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
